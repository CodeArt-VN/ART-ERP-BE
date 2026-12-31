using System.Collections.Concurrent;
using CA.DAL;
using CA.OSM.Execution.Contracts;
using CA.OSM.Execution.Infrastructure.Helpers;
using CA.OSM.Execution.Infrastructure.Providers;
using Microsoft.Extensions.Options;

namespace CA.OSM.Execution.Infrastructure.Workers;

/// <summary>
/// Claims per-channel batches, loads recipients from CA.OSM over HTTP, delivers through providers,
/// and writes delivery rows with idempotency keys before calling a provider.
/// </summary>
public sealed class OsmExecDispatcherWorker : OsmExecWorkerBase
{
    private readonly Dictionary<string, INotificationProvider> _providers;
    private readonly IOsmConfigClient _config;
    private readonly DistributedRateLimiter _rateLimiter;
    private readonly ConcurrentDictionary<string, ChannelPool> _pools = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _instance = $"{Environment.MachineName}:{Environment.ProcessId}";

    /// <summary>Creates the worker.</summary>
    /// <param name="db">Execution data access factory.</param>
    /// <param name="tenants">Tenant registry.</param>
    /// <param name="options">Service options.</param>
    /// <param name="providers">Channel providers.</param>
    /// <param name="config">Config-plane client.</param>
    /// <param name="rateLimiter">Distributed rate limiter.</param>
    /// <param name="logger">Logger.</param>
    public OsmExecDispatcherWorker(
        OsmExecDb db,
        TenantRegistry tenants,
        IOptions<OsmExecOptions> options,
        IEnumerable<INotificationProvider> providers,
        IOsmConfigClient config,
        DistributedRateLimiter rateLimiter,
        ILogger<OsmExecDispatcherWorker> logger)
        : base(db, tenants, options, logger)
    {
        _providers = providers.ToDictionary(p => p.ChannelCode, StringComparer.OrdinalIgnoreCase);
        _config = config;
        _rateLimiter = rateLimiter;
    }

    /// <inheritdoc />
    protected override async Task<bool> RunOnceAsync(string tenantId, CancellationToken ct)
    {
        await using var scope = Db.Open(tenantId);
        var db = scope.Db;

        var pending = await db.QueryAsync<string>(
            """
            SELECT DISTINCT ChannelCode FROM dbo.tbl_OSM_ExecBatch
            WHERE TenantId = @TenantId
              AND Status IN ('Pending', 'Claimed')
              AND (Status = 'Pending' OR LeaseUntil < SYSUTCDATETIME())
            """,
            new { TenantId = tenantId },
            cancellationToken: ct,
            role: DbRole.Primary);
        if (pending.Count == 0) return false;

        var started = false;
        foreach (var channel in pending)
        {
            var pool = _pools.GetOrAdd($"{tenantId}|{channel}", _ => new ChannelPool());
            var free = Math.Max(1, Options.SendsPerBatch) - pool.Running;
            if (free <= 0) continue;

            var workerId = SqlHelpers.Truncate($"{_instance}:{Guid.NewGuid():N}", 64)!;
            var batches = await ClaimAsync(db, tenantId, channel, free, workerId, ct);
            foreach (var batch in batches)
            {
                pool.Start(() => ProcessAsync(tenantId, batch, ct));
                started = true;
            }
        }

        return started;
    }

    /// <summary>Waits until every running batch has finished.</summary>
    /// <returns>A task that completes when the pools are idle.</returns>
    public Task DrainAsync() => Task.WhenAll(_pools.Values.Select(p => p.DrainAsync()));

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await DrainAsync().WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private Task<IReadOnlyList<BatchRow>> ClaimAsync(IDataAccess db, string tenantId, string channel, int count, string workerId, CancellationToken ct)
        => db.QueryAsync<BatchRow>(
            """
            WITH claim AS (
                SELECT TOP (@Count) b.*
                FROM dbo.tbl_OSM_ExecBatch b WITH (UPDLOCK, READPAST, ROWLOCK)
                INNER JOIN dbo.tbl_OSM_ExecCampaign c WITH (READPAST)
                    ON c.TenantId = b.TenantId AND c.CampaignId = b.CampaignId
                WHERE b.TenantId = @TenantId
                  AND b.ChannelCode = @Channel
                  AND b.Status IN ('Pending', 'Claimed')
                  AND (b.Status = 'Pending' OR b.LeaseUntil < SYSUTCDATETIME())
                  AND c.ActualState = 'Running'
                  AND c.DesiredState = 'Running'
                  AND c.Epoch = b.Epoch
                ORDER BY b.BatchId
            )
            UPDATE claim
            SET Attempt = CASE WHEN Status = 'Claimed' AND LeaseOwner IS NOT NULL THEN Attempt + 1 ELSE Attempt END,
                Status = 'Claimed',
                LeaseOwner = @WorkerId,
                LeaseUntil = DATEADD(SECOND, @Lease, SYSUTCDATETIME()),
                UpdatedAt = SYSUTCDATETIME()
            OUTPUT INSERTED.TenantId, INSERTED.CampaignId, INSERTED.BatchId, INSERTED.ChannelCode, INSERTED.Epoch,
                   INSERTED.RangeStart, INSERTED.RangeEnd, INSERTED.Attempt, INSERTED.LeaseOwner;
            """,
            new
            {
                Count = count,
                TenantId = tenantId,
                Channel = channel,
                WorkerId = workerId,
                Lease = Math.Max(15, Options.LeaseSeconds)
            },
            ct,
            role: DbRole.Primary);

    private async Task ProcessAsync(string tenantId, BatchRow batch, CancellationToken stopping)
    {
        await using var scope = Db.Open(tenantId);
        var db = scope.Db;
        using var lease = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        var heartbeat = HeartbeatAsync(tenantId, batch, lease);

        try
        {
            if (batch.Attempt >= Math.Max(1, Options.MaxRetries))
            {
                await FailAsync(db, batch, "Lease expired too many times.", permanent: true);
                return;
            }

            var campaign = await LoadCampaignAsync(db, batch, lease.Token);
            var gate = Gate(campaign, batch);
            if (gate == CampaignGate.Stop)
            {
                await CancelAsync(db, batch);
                return;
            }
            if (gate != CampaignGate.Run)
            {
                await ReleaseAsync(db, batch);
                return;
            }

            var snapshot = CampaignSnapshot.Parse(campaign!.SnapshotJson);
            var recipients = await LoadRecipientsAsync(tenantId, batch, snapshot, lease.Token);

            campaign = await LoadCampaignAsync(db, batch, lease.Token);
            gate = Gate(campaign, batch);
            if (gate == CampaignGate.Stop)
            {
                await CancelAsync(db, batch);
                return;
            }
            if (gate != CampaignGate.Run)
            {
                await ReleaseAsync(db, batch);
                return;
            }

            if (batch.ChannelCode.Equals(Channels.InApp, StringComparison.OrdinalIgnoreCase))
                await DeliverInAppAsync(tenantId, db, batch, recipients, snapshot, lease.Token);
            else
                await SendAsync(tenantId, db, batch, recipients, snapshot, lease.Token);

            campaign = await LoadCampaignAsync(db, batch, lease.Token);
            gate = Gate(campaign, batch);
            if (gate == CampaignGate.Stop)
            {
                await CancelAsync(db, batch);
                return;
            }
            if (gate != CampaignGate.Run)
            {
                await ReleaseAsync(db, batch);
                return;
            }

            await CompleteAsync(db, batch);
        }
        catch (OperationCanceledException) when (lease.IsCancellationRequested)
        {
            await ReleaseAsync(db, batch);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Batch {BatchId} of campaign {CampaignId} failed", batch.BatchId, batch.CampaignId);
            try
            {
                await FailAsync(db, batch, ex.Message, permanent: batch.Attempt + 1 >= Options.MaxRetries);
            }
            catch (Exception inner)
            {
                Logger.LogError(inner, "Could not record failure of batch {BatchId}", batch.BatchId);
            }
        }
        finally
        {
            await lease.CancelAsync();
            await heartbeat;
        }
    }

    private static CampaignGate Gate(CampaignRow? campaign, BatchRow batch)
    {
        if (campaign is null) return CampaignGate.Pause;
        if (campaign.DesiredState == "Stopped" || campaign.ActualState == "Stopped") return CampaignGate.Stop;
        if (campaign.DesiredState == "Paused" || campaign.ActualState == "Paused") return CampaignGate.Pause;
        if (campaign.Epoch != batch.Epoch) return CampaignGate.Pause;
        if (campaign.DesiredState != "Running" || campaign.ActualState != "Running") return CampaignGate.Pause;
        return CampaignGate.Run;
    }

    private static Task<CampaignRow?> LoadCampaignAsync(IDataAccess db, BatchRow batch, CancellationToken ct)
        => db.QueryFirstOrDefaultAsync<CampaignRow>(
            """
            SELECT TenantId, CampaignId, Epoch, DesiredState, ActualState, SnapshotJson
            FROM dbo.tbl_OSM_ExecCampaign
            WHERE TenantId = @TenantId AND CampaignId = @CampaignId
            """,
            new { batch.TenantId, batch.CampaignId },
            ct);

    private async Task HeartbeatAsync(string tenantId, BatchRow batch, CancellationTokenSource lease)
    {
        await using var scope = Db.Open(tenantId);
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(15, Options.LeaseSeconds) / 3.0));
            while (await timer.WaitForNextTickAsync(lease.Token))
            {
                var renewed = await scope.Db.ExecuteAsync(
                    """
                    UPDATE dbo.tbl_OSM_ExecBatch
                    SET LeaseUntil = DATEADD(SECOND, @Lease, SYSUTCDATETIME()), UpdatedAt = SYSUTCDATETIME()
                    WHERE TenantId = @TenantId AND CampaignId = @CampaignId AND BatchId = @BatchId
                      AND LeaseOwner = @WorkerId AND Status = 'Claimed'
                    """,
                    new
                    {
                        batch.TenantId,
                        batch.CampaignId,
                        batch.BatchId,
                        WorkerId = batch.LeaseOwner,
                        Lease = Math.Max(15, Options.LeaseSeconds)
                    },
                    lease.Token);
                if (renewed == 0)
                {
                    await lease.CancelAsync();
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Lease renewal failed for batch {BatchId}", batch.BatchId);
            await lease.CancelAsync();
        }
    }

    private async Task<IReadOnlyList<SubscriberRow>> LoadRecipientsAsync(
        string tenantId, BatchRow batch, CampaignSnapshot snapshot, CancellationToken ct)
    {
        var items = new List<SubscriberRow>();
        string? cursor = null;
        while (!ct.IsCancellationRequested)
        {
            var page = await _config.GetSubscribersAsync(tenantId, new SubscriberQuery
            {
                AudienceType = snapshot.AudienceType,
                AudienceJson = snapshot.AudienceJson,
                From = batch.RangeStart,
                To = batch.RangeEnd,
                Cursor = cursor,
                Limit = 5000,
                IDCategory = snapshot.IDCategory,
                ChannelCode = batch.ChannelCode
            }, ct);
            items.AddRange(page.Items);
            if (!page.HasMore || string.IsNullOrWhiteSpace(page.Next)) break;
            cursor = page.Next;
        }

        return items;
    }

    private async Task DeliverInAppAsync(
        string tenantId,
        IDataAccess db,
        BatchRow batch,
        IReadOnlyList<SubscriberRow> recipients,
        CampaignSnapshot snapshot,
        CancellationToken ct)
    {
        var renderer = new ContentRenderer([], snapshot.Title, snapshot.Body, snapshot.DataJson, false);
        var inbox = new List<InAppInboxWrite>();
        foreach (var recipient in recipients)
        {
            ct.ThrowIfCancellationRequested();
            if (!await TryInsertDeliveryAsync(db, batch, recipient.UserKey, "Queued", ct))
                continue;

            if (!recipient.IsEnabled)
            {
                await UpdateDeliveryAsync(db, batch, recipient.UserKey, "Skipped", null, "OPT_OUT", ct);
                continue;
            }

            var content = renderer.For(recipient.PreferredLang);
            inbox.Add(new InAppInboxWrite(recipient.UserKey, batch.CampaignId, content.Title, SqlHelpers.Truncate(content.Body, 500), renderer.ClickAction));
            await UpdateDeliveryAsync(db, batch, recipient.UserKey, "Delivered", null, null, ct);
        }

        if (inbox.Count > 0)
            await _config.WriteInAppInboxAsync(tenantId, inbox, ct);
    }

    private async Task SendAsync(
        string tenantId,
        IDataAccess db,
        BatchRow batch,
        IReadOnlyList<SubscriberRow> recipients,
        CampaignSnapshot snapshot,
        CancellationToken ct)
    {
        if (!_providers.TryGetValue(batch.ChannelCode, out var provider))
            throw new InvalidOperationException($"No provider for channel {batch.ChannelCode}.");

        var renderer = new ContentRenderer([], snapshot.Title, snapshot.Body, snapshot.DataJson, batch.ChannelCode == Channels.Email);
        var jobs = new List<(SubscriberRow Recipient, string Address, string? Platform)>();

        foreach (var recipient in recipients)
        {
            if (!recipient.IsEnabled)
            {
                if (await TryInsertDeliveryAsync(db, batch, recipient.UserKey, "Skipped", ct))
                    await UpdateDeliveryAsync(db, batch, recipient.UserKey, "Skipped", null, "OPT_OUT", ct);
                continue;
            }

            switch (batch.ChannelCode)
            {
                case Channels.Push:
                    var devices = await _config.GetDeviceEndpointsAsync(tenantId, recipient.UserKey, ct);
                    if (devices.Items.Count == 0)
                    {
                        if (await TryInsertDeliveryAsync(db, batch, recipient.UserKey, "Skipped", ct))
                            await UpdateDeliveryAsync(db, batch, recipient.UserKey, "Skipped", null, "NO_ADDRESS", ct);
                        continue;
                    }

                    foreach (var device in devices.Items)
                        jobs.Add((recipient, device.Token, device.Platform));
                    break;
                case Channels.Email when !string.IsNullOrWhiteSpace(recipient.Email):
                    jobs.Add((recipient, recipient.Email, null));
                    break;
                case Channels.Sms when !string.IsNullOrWhiteSpace(recipient.Phone):
                    jobs.Add((recipient, recipient.Phone, null));
                    break;
                case Channels.Webhook:
                    jobs.Add((recipient, recipient.UserKey, null));
                    break;
                default:
                    if (await TryInsertDeliveryAsync(db, batch, recipient.UserKey, "Skipped", ct))
                        await UpdateDeliveryAsync(db, batch, recipient.UserKey, "Skipped", null, "NO_ADDRESS", ct);
                    break;
            }
        }

        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Options.SendsPerBatch, 1, 256), CancellationToken = ct };
        await Parallel.ForEachAsync(jobs, parallel, async (job, token) =>
        {
            var campaign = await LoadCampaignAsync(db, batch, token);
            var gate = Gate(campaign, batch);
            if (gate != CampaignGate.Run) return;

            if (!await TryInsertDeliveryAsync(db, batch, job.Recipient.UserKey + ":" + job.Address, "Queued", token))
                return;

            var rateKey = $"osm:{tenantId}:{batch.ChannelCode}:{provider.GetType().Name}";
            await _rateLimiter.WaitAsync(rateKey, token);

            campaign = await LoadCampaignAsync(db, batch, token);
            if (Gate(campaign, batch) != CampaignGate.Run) return;

            var content = renderer.For(job.Recipient.PreferredLang);
            var request = new NotificationRequest(
                tenantId, batch.CampaignId, job.Recipient.UserKey, job.Address,
                content.Title, content.Body, renderer.Data, job.Platform);
            var result = await SendWithRetryAsync(provider, request, token);
            await UpdateDeliveryAsync(
                db,
                batch,
                job.Recipient.UserKey + ":" + job.Address,
                result.Success ? "Sent" : "Failed",
                result.ProviderMsgId,
                result.ErrorCode,
                token);
        });
    }

    private async Task<bool> TryInsertDeliveryAsync(IDataAccess db, BatchRow batch, string recipient, string status, CancellationToken ct)
    {
        try
        {
            await db.ExecuteAsync(
                """
                INSERT INTO dbo.tbl_OSM_ExecDelivery
                    (TenantId, CampaignId, BatchId, RecipientKey, ChannelCode, AttemptNo, IdempotencyKey, Status, CreatedAt)
                VALUES
                    (@TenantId, @CampaignId, @BatchId, @RecipientKey, @ChannelCode, @AttemptNo, @IdempotencyKey, @Status, SYSUTCDATETIME())
                """,
                new
                {
                    batch.TenantId,
                    batch.CampaignId,
                    batch.BatchId,
                    RecipientKey = SqlHelpers.Truncate(recipient, 128),
                    batch.ChannelCode,
                    AttemptNo = Math.Max(1, batch.Attempt + 1),
                    IdempotencyKey = IdempotencyOf(batch, recipient),
                    Status = status
                }, ct);
            return true;
        }
        catch (Exception ex) when (SqlHelpers.IsDuplicateKey(ex))
        {
            return false;
        }
    }

    private static Task UpdateDeliveryAsync(
        IDataAccess db, BatchRow batch, string recipient, string status, string? messageId, string? error, CancellationToken ct)
        => db.ExecuteAsync(
            """
            UPDATE dbo.tbl_OSM_ExecDelivery
            SET Status = @Status, ProviderMsgId = @ProviderMsgId, ErrorCode = @ErrorCode,
                SentAt = CASE WHEN @Status IN ('Sent', 'Delivered') THEN SYSUTCDATETIME() ELSE SentAt END
            WHERE TenantId = @TenantId AND IdempotencyKey = @IdempotencyKey
            """,
            new
            {
                batch.TenantId,
                IdempotencyKey = IdempotencyOf(batch, recipient),
                Status = status,
                ProviderMsgId = SqlHelpers.Truncate(messageId, 128),
                ErrorCode = SqlHelpers.Truncate(error, 64)
            }, ct);

    private static string IdempotencyOf(BatchRow batch, string recipient)
        => SqlHelpers.Truncate($"{batch.CampaignId}:{batch.ChannelCode}:{recipient}", 200)!;

    private async Task<ProviderResult> SendWithRetryAsync(INotificationProvider provider, NotificationRequest request, CancellationToken ct)
    {
        ProviderResult result = ProviderResult.Failed("UNKNOWN");
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (attempt > 0) await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt * attempt + Random.Shared.Next(100)), ct);
            try
            {
                result = await provider.SendAsync(request, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
            {
                result = ProviderResult.Failed("NETWORK", transient: true);
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Provider {Channel} threw", provider.ChannelCode);
                return ProviderResult.Failed("PROVIDER_ERROR");
            }

            if (!result.Transient) break;
        }

        return result;
    }

    private static Task CompleteAsync(IDataAccess db, BatchRow batch)
        => db.ExecuteAsync(
            """
            UPDATE dbo.tbl_OSM_ExecBatch
            SET Status = 'Done', LeaseOwner = NULL, LeaseUntil = NULL, LastError = NULL, UpdatedAt = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND CampaignId = @CampaignId AND BatchId = @BatchId
              AND LeaseOwner = @WorkerId AND Status = 'Claimed'
            """,
            new { batch.TenantId, batch.CampaignId, batch.BatchId, WorkerId = batch.LeaseOwner },
            CancellationToken.None);

    private async Task FailAsync(IDataAccess db, BatchRow batch, string error, bool permanent)
    {
        var next = permanent ? "Failed" : "Pending";
        await db.ExecuteAsync(
            """
            UPDATE dbo.tbl_OSM_ExecBatch
            SET Status = @Status, LeaseOwner = NULL, LeaseUntil = NULL, LastError = @Error, UpdatedAt = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND CampaignId = @CampaignId AND BatchId = @BatchId
            """,
            new
            {
                batch.TenantId,
                batch.CampaignId,
                batch.BatchId,
                Status = next,
                Error = SqlHelpers.Truncate(error, 500)
            },
            CancellationToken.None);
    }

    private static Task ReleaseAsync(IDataAccess db, BatchRow batch)
        => db.ExecuteAsync(
            """
            UPDATE dbo.tbl_OSM_ExecBatch
            SET Status = 'Pending', LeaseOwner = NULL, LeaseUntil = NULL, UpdatedAt = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND CampaignId = @CampaignId AND BatchId = @BatchId AND Status = 'Claimed'
            """,
            new { batch.TenantId, batch.CampaignId, batch.BatchId },
            CancellationToken.None);

    private static Task CancelAsync(IDataAccess db, BatchRow batch)
        => db.ExecuteAsync(
            """
            UPDATE dbo.tbl_OSM_ExecBatch
            SET Status = 'Cancelled', LeaseOwner = NULL, LeaseUntil = NULL, UpdatedAt = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND CampaignId = @CampaignId AND BatchId = @BatchId AND Status = 'Claimed'
            """,
            new { batch.TenantId, batch.CampaignId, batch.BatchId },
            CancellationToken.None);

    private enum CampaignGate { Run, Pause, Stop }

    private sealed class ChannelPool
    {
        private readonly ConcurrentDictionary<Task, byte> _tasks = new();
        public int Running => _tasks.Count;

        public void Start(Func<Task> work)
        {
            var task = Task.Run(work);
            _tasks.TryAdd(task, 0);
            _ = task.ContinueWith(t => _tasks.TryRemove(t, out _), TaskScheduler.Default);
        }

        public Task DrainAsync() => Task.WhenAll(_tasks.Keys).ContinueWith(_ => { }, TaskScheduler.Default);
    }

    private sealed class BatchRow
    {
        public string TenantId { get; set; } = string.Empty;
        public long CampaignId { get; set; }
        public long BatchId { get; set; }
        public string ChannelCode { get; set; } = string.Empty;
        public int Epoch { get; set; }
        public string RangeStart { get; set; } = string.Empty;
        public string RangeEnd { get; set; } = string.Empty;
        public int Attempt { get; set; }
        public string LeaseOwner { get; set; } = string.Empty;
    }

    private sealed class CampaignRow
    {
        public string TenantId { get; set; } = string.Empty;
        public long CampaignId { get; set; }
        public int Epoch { get; set; }
        public string DesiredState { get; set; } = string.Empty;
        public string ActualState { get; set; } = string.Empty;
        public string SnapshotJson { get; set; } = string.Empty;
    }
}

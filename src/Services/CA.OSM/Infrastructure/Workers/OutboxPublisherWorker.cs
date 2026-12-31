using System.Text.Json;
using CA.DAL;
using CA.OSM.Contracts;
using CA.OSM.Infrastructure.Helpers;
using Microsoft.Extensions.Options;

namespace CA.OSM.Infrastructure.Workers;

/// <summary>Discovers active tenants, promotes due scheduled campaigns and publishes pending outbox events.</summary>
public sealed class OutboxPublisherWorker : BackgroundService
{
    private readonly CatalogTenants _catalog;
    private readonly UseDb _db;
    private readonly OsmExecutionClient _execution;
    private readonly TenantRegistry _tenants;
    private readonly OsmOptions _options;
    private readonly ILogger<OutboxPublisherWorker> _logger;

    /// <summary>Creates the worker.</summary>
    /// <param name="catalog">Catalog tenant reader.</param>
    /// <param name="db">Tenant data access factory.</param>
    /// <param name="execution">Execution plane client.</param>
    /// <param name="tenants">Tenant registry.</param>
    /// <param name="options">Service options.</param>
    /// <param name="logger">Logger.</param>
    public OutboxPublisherWorker(
        CatalogTenants catalog,
        UseDb db,
        OsmExecutionClient execution,
        TenantRegistry tenants,
        IOptions<OsmOptions> options,
        ILogger<OutboxPublisherWorker> logger)
    {
        _catalog = catalog;
        _db = db;
        _execution = execution;
        _tenants = tenants;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Workers.Enabled)
        {
            _logger.LogInformation("Outbox publisher is disabled.");
            return;
        }

        var delay = TimeSpan.FromMilliseconds(Math.Max(500, _options.Workers.PollIntervalMs));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DiscoverAsync(stoppingToken);
                foreach (var tenant in _tenants.All())
                {
                    if (stoppingToken.IsCancellationRequested) break;
                    try
                    {
                        await PublishTenantAsync(tenant, stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Outbox publisher failed for tenant {TenantId}", tenant);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Outbox publisher pass failed");
            }

            await Task.Delay(delay, stoppingToken);
        }
    }

    private async Task DiscoverAsync(CancellationToken ct)
    {
        try
        {
            foreach (var tenant in await _catalog.ListActiveAsync(ct))
                _tenants.Observe(tenant);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Catalog tenant discovery failed");
        }
    }

    private async Task PublishTenantAsync(string tenantId, CancellationToken ct)
    {
        await using var scope = _db.Open(tenantId);
        var db = scope.Db;
        await PromoteScheduledAsync(db, tenantId, ct);

        var pending = await db.QueryAsync<OutboxRow>(
            """
            SELECT TOP (50) Id, EventId, EventType, CampaignId, Epoch, PayloadJson, RetryCount
            FROM dbo.tbl_OSM_OutboxEvent WITH (READPAST, UPDLOCK, ROWLOCK)
            WHERE Status = 0
            ORDER BY Id
            """,
            cancellationToken: ct);
        foreach (var row in pending)
        {
            try
            {
                await PublishOneAsync(tenantId, row, ct);
                await db.ExecuteAsync(
                    "UPDATE dbo.tbl_OSM_OutboxEvent SET Status = 1, ProcessedDate = SYSUTCDATETIME() WHERE Id = @Id AND Status = 0",
                    new { row.Id }, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Outbox {EventId} for tenant {TenantId} failed", row.EventId, tenantId);
                await db.ExecuteAsync(
                    """
                    UPDATE dbo.tbl_OSM_OutboxEvent
                    SET RetryCount = RetryCount + 1,
                        LastError = @Error,
                        Status = CASE WHEN RetryCount + 1 >= 8 THEN 2 ELSE 0 END
                    WHERE Id = @Id
                    """,
                    new { row.Id, Error = SqlHelpers.Truncate(ex.Message, 500) }, ct);
            }
        }
    }

    private async Task PromoteScheduledAsync(IDataAccess db, string tenantId, CancellationToken ct)
    {
        var due = await db.QueryAsync<DueCampaign>(
            """
            SELECT Id, Epoch, ChannelsCsv, AudienceType, AudienceJson, Title, Body, DataJson, IDCategory, IDTemplate
            FROM dbo.tbl_OSM_Campaign WITH (READPAST, UPDLOCK, ROWLOCK)
            WHERE IsDeleted = 0 AND DesiredState = 'Scheduled'
              AND ScheduleTime IS NOT NULL AND ScheduleTime <= SYSUTCDATETIME()
            """,
            cancellationToken: ct);
        foreach (var campaign in due)
        {
            await UseDb.InTransactionAsync(db, async () =>
            {
                var updated = await db.ExecuteAsync(
                    """
                    UPDATE dbo.tbl_OSM_Campaign
                    SET DesiredState = 'Running', ActualState = 'Running', ModifiedDate = SYSUTCDATETIME()
                    WHERE Id = @Id AND DesiredState = 'Scheduled'
                    """,
                    new { campaign.Id }, ct);
                if (updated == 0) return false;

                var snapshot = JsonSerializer.Serialize(new
                {
                    ChannelsCsv = campaign.ChannelsCsv,
                    campaign.AudienceType,
                    campaign.AudienceJson,
                    campaign.Title,
                    campaign.Body,
                    campaign.DataJson,
                    campaign.IDCategory,
                    TemplateId = campaign.IDTemplate
                }, SqlHelpers.Json);
                var eventId = await db.ExecuteScalarAsync<Guid>(
                    """
                    INSERT INTO dbo.tbl_OSM_OutboxEvent (EventType, CampaignId, Epoch, PayloadJson, Status)
                    OUTPUT INSERTED.EventId
                    VALUES (@EventType, @CampaignId, @Epoch, @PayloadJson, 0)
                    """,
                    new
                    {
                        EventType = DispatchCampaignEvent.EventType,
                        CampaignId = campaign.Id,
                        campaign.Epoch,
                        PayloadJson = "{}"
                    }, ct);
                var payload = new DispatchCampaignEvent(eventId, campaign.Id, tenantId, campaign.Epoch, "Running", snapshot);
                await db.ExecuteAsync(
                    "UPDATE dbo.tbl_OSM_OutboxEvent SET PayloadJson = @PayloadJson WHERE EventId = @EventId",
                    new { EventId = eventId, PayloadJson = JsonSerializer.Serialize(payload, SqlHelpers.Json) }, ct);
                return true;
            }, ct);
        }
    }

    private async Task PublishOneAsync(string tenantId, OutboxRow row, CancellationToken ct)
    {
        if (row.EventType == DispatchCampaignEvent.EventType)
        {
            var payload = JsonSerializer.Deserialize<DispatchCampaignEvent>(row.PayloadJson, SqlHelpers.Json)
                ?? throw new InvalidOperationException("Dispatch payload is invalid.");
            if (payload.MessageId == Guid.Empty) payload = payload with { MessageId = row.EventId };
            await _execution.DispatchAsync(tenantId, payload, ct);
            return;
        }

        if (row.EventType == CampaignControlEvent.EventType)
        {
            var payload = JsonSerializer.Deserialize<CampaignControlEvent>(row.PayloadJson, SqlHelpers.Json)
                ?? throw new InvalidOperationException("Control payload is invalid.");
            if (payload.MessageId == Guid.Empty) payload = payload with { MessageId = row.EventId };
            await _execution.ControlAsync(tenantId, payload, ct);
            return;
        }

        throw new InvalidOperationException($"Unknown outbox event type '{row.EventType}'.");
    }

    private sealed class OutboxRow
    {
        public long Id { get; set; }
        public Guid EventId { get; set; }
        public string EventType { get; set; } = string.Empty;
        public int? CampaignId { get; set; }
        public int? Epoch { get; set; }
        public string PayloadJson { get; set; } = string.Empty;
        public byte RetryCount { get; set; }
    }

    private sealed class DueCampaign
    {
        public int Id { get; set; }
        public int Epoch { get; set; }
        public string ChannelsCsv { get; set; } = string.Empty;
        public byte AudienceType { get; set; }
        public string? AudienceJson { get; set; }
        public string? Title { get; set; }
        public string? Body { get; set; }
        public string? DataJson { get; set; }
        public int IDCategory { get; set; }
        public int? IDTemplate { get; set; }
    }
}

using CA.DAL;
using CA.OSM.Execution.Infrastructure.Helpers;
using Microsoft.Extensions.Options;

namespace CA.OSM.Execution.Infrastructure.Workers;

/// <summary>
/// Splits pending <c>tbl_OSM_ExecCampaign</c> rows into per-channel <c>tbl_OSM_ExecBatch</c> ranges.
/// Audience ids come from CA.OSM over HTTP. Multi-tenant: every pass is scoped to one tenant.
/// </summary>
public sealed class OsmExecPlannerWorker : OsmExecWorkerBase
{
    private readonly IOsmConfigClient _config;

    /// <summary>Creates the worker.</summary>
    /// <param name="db">Tenant data access factory.</param>
    /// <param name="tenants">Tenant registry.</param>
    /// <param name="options">Service options.</param>
    /// <param name="config">Config-plane client.</param>
    /// <param name="logger">Logger.</param>
    public OsmExecPlannerWorker(
        OsmExecDb db,
        TenantRegistry tenants,
        IOptions<OsmExecOptions> options,
        IOsmConfigClient config,
        ILogger<OsmExecPlannerWorker> logger)
        : base(db, tenants, options, logger)
    {
        _config = config;
    }

    /// <inheritdoc />
    protected override async Task<bool> RunOnceAsync(string tenantId, CancellationToken ct)
    {
        await using var scope = Db.Open(tenantId);
        var db = scope.Db;
        var size = Math.Clamp(Options.BatchSize, 5000, 10000);

        var campaign = await db.QueryFirstOrDefaultAsync<PlanRow>(
            """
            UPDATE c
            SET UpdatedAt = SYSUTCDATETIME()
            OUTPUT INSERTED.TenantId, INSERTED.CampaignId, INSERTED.Epoch, INSERTED.SnapshotJson
            FROM (
                SELECT TOP (1) *
                FROM dbo.tbl_OSM_ExecCampaign WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE TenantId = @TenantId AND ActualState IN ('Planning', 'Queued') AND DesiredState = 'Running'
                ORDER BY UpdatedAt, CampaignId
            ) c
            """,
            new { TenantId = tenantId },
            ct,
            role: DbRole.Primary);
        if (campaign is null) return false;

        var snapshot = CampaignSnapshot.Parse(campaign.SnapshotJson);
        var channels = snapshot.ChannelList();
        if (channels.Count == 0)
        {
            await CompleteEmptyAsync(db, campaign, ct);
            return true;
        }

        var slices = await SliceAsync(tenantId, snapshot, size, ct);
        var total = slices.Sum(s => s.Count);
        if (total == 0)
        {
            await CompleteEmptyAsync(db, campaign, ct);
            return true;
        }

        var created = DateTime.UtcNow;
        long batchId = 0;
        var batches = new List<BatchInsert>();
        foreach (var channel in channels)
        {
            foreach (var slice in slices)
            {
                batchId++;
                batches.Add(new BatchInsert
                {
                    TenantId = campaign.TenantId,
                    CampaignId = campaign.CampaignId,
                    BatchId = batchId,
                    ChannelCode = channel,
                    Epoch = campaign.Epoch,
                    RangeStart = slice.Start,
                    RangeEnd = slice.End,
                    Status = "Pending",
                    Attempt = 0,
                    UpdatedAt = created
                });
            }
        }

        await OsmExecDb.InTransactionAsync(db, async () =>
        {
            await db.BulkInsertAsync("dbo.tbl_OSM_ExecBatch", batches, 5000, cancellationToken: ct);
            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_OSM_ExecCampaign
                SET ActualState = 'Running', TotalTarget = @Total, UpdatedAt = SYSUTCDATETIME()
                WHERE TenantId = @TenantId AND CampaignId = @CampaignId AND ActualState = 'Planning'
                """,
                new { campaign.TenantId, campaign.CampaignId, Total = total },
                ct);
            return true;
        }, ct);

        Logger.LogInformation(
            "Planned campaign {CampaignId}: {Total} users in {Batches} batches",
            campaign.CampaignId, total, batches.Count);
        return true;
    }

    private async Task<IReadOnlyList<Slice>> SliceAsync(string tenantId, CampaignSnapshot snapshot, int size, CancellationToken ct)
    {
        var slices = new List<Slice>();
        string? cursor = null;
        while (!ct.IsCancellationRequested)
        {
            var page = await _config.GetSubscribersAsync(tenantId, new SubscriberQuery
            {
                AudienceType = snapshot.AudienceType,
                AudienceJson = snapshot.AudienceJson,
                Cursor = cursor,
                Limit = size,
                IDCategory = snapshot.IDCategory
            }, ct);
            if (page.Items.Count == 0) break;

            slices.Add(new Slice(
                page.Items[0].Id.ToString(),
                page.Items[^1].Id.ToString(),
                page.Items.Count));
            if (!page.HasMore || string.IsNullOrWhiteSpace(page.Next)) break;
            cursor = page.Next;
        }

        return slices;
    }

    private static Task CompleteEmptyAsync(IDataAccess db, PlanRow campaign, CancellationToken ct)
        => db.ExecuteAsync(
            """
            UPDATE dbo.tbl_OSM_ExecCampaign
            SET ActualState = 'Completed', TotalTarget = 0, ProcessedCount = 0, SentCount = 0, FailedCount = 0,
                UpdatedAt = SYSUTCDATETIME(), CompletedAt = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND CampaignId = @CampaignId
            """,
            new { campaign.TenantId, campaign.CampaignId },
            ct);

    private sealed class PlanRow
    {
        public string TenantId { get; set; } = string.Empty;
        public long CampaignId { get; set; }
        public int Epoch { get; set; }
        public string SnapshotJson { get; set; } = string.Empty;
    }

    private sealed class BatchInsert
    {
        public string TenantId { get; set; } = string.Empty;
        public long CampaignId { get; set; }
        public long BatchId { get; set; }
        public string ChannelCode { get; set; } = string.Empty;
        public int Epoch { get; set; }
        public string RangeStart { get; set; } = string.Empty;
        public string RangeEnd { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public int Attempt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    private readonly record struct Slice(string Start, string End, int Count);
}

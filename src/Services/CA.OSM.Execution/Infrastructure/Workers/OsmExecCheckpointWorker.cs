using CA.DAL;
using CA.OSM.Execution.Contracts;
using Microsoft.Extensions.Options;

namespace CA.OSM.Execution.Infrastructure.Workers;

/// <summary>
/// Aggregates delivery results into <c>tbl_OSM_ExecCheckpoint</c> and updates campaign totals.
/// </summary>
public sealed class OsmExecCheckpointWorker : OsmExecWorkerBase
{
    private readonly ILogger<OsmExecCheckpointWorker> _log;
    private readonly IOsmConfigClient _config;

    /// <summary>Creates the worker.</summary>
    /// <param name="db">Tenant data access factory.</param>
    /// <param name="tenants">Tenant registry.</param>
    /// <param name="options">Service options.</param>
    /// <param name="config">Config-plane client.</param>
    /// <param name="logger">Logger.</param>
    public OsmExecCheckpointWorker(
        OsmExecDb db,
        TenantRegistry tenants,
        IOptions<OsmExecOptions> options,
        IOsmConfigClient config,
        ILogger<OsmExecCheckpointWorker> logger)
        : base(db, tenants, options, logger)
    {
        _log = logger;
        _config = config;
    }

    /// <inheritdoc />
    protected override TimeSpan IdleDelay => TimeSpan.FromMilliseconds(Math.Max(200, Options.CheckpointFlushMs));

    /// <inheritdoc />
    protected override async Task<bool> RunOnceAsync(string tenantId, CancellationToken ct)
    {
        await using var scope = Db.Open(tenantId);
        var db = scope.Db;

        var campaign = await db.QueryFirstOrDefaultAsync<CampaignRow>(
            """
            SELECT TOP (1) TenantId, CampaignId, Epoch, ProcessedCount, SentCount, FailedCount, TotalTarget
            FROM dbo.tbl_OSM_ExecCampaign WITH (UPDLOCK, READPAST, ROWLOCK)
            WHERE TenantId = @TenantId AND ActualState = 'Running'
            ORDER BY UpdatedAt, CampaignId
            """,
            new { TenantId = tenantId },
            cancellationToken: ct,
            role: DbRole.Primary);
        if (campaign is null) return false;

        var stats = await db.QueryFirstOrDefaultAsync<StatsRow>(
            """
            SELECT
                COUNT(1) AS Processed,
                SUM(CASE WHEN Status IN ('Sent', 'Delivered') THEN 1 ELSE 0 END) AS Sent,
                SUM(CASE WHEN Status = 'Failed' THEN 1 ELSE 0 END) AS Failed
            FROM dbo.tbl_OSM_ExecDelivery
            WHERE TenantId = @TenantId AND CampaignId = @CampaignId
            """,
            new { campaign.TenantId, campaign.CampaignId },
            ct,
            role: DbRole.ReadOnly) ?? new StatsRow();

        var processed = stats.Processed;
        var sent = stats.Sent;
        var failed = stats.Failed;
        var deltaProcessed = processed - campaign.ProcessedCount;
        var deltaSent = sent - campaign.SentCount;
        var deltaFailed = failed - campaign.FailedCount;

        if (deltaProcessed != 0 || deltaSent != 0 || deltaFailed != 0)
        {
            var seq = await db.ExecuteScalarAsync<long>(
                """
                SELECT ISNULL(MAX(Seq), 0) + 1
                FROM dbo.tbl_OSM_ExecCheckpoint
                WHERE TenantId = @TenantId AND CampaignId = @CampaignId
                """,
                new { campaign.TenantId, campaign.CampaignId },
                ct);

            await db.ExecuteAsync(
                """
                INSERT INTO dbo.tbl_OSM_ExecCheckpoint
                    (TenantId, CampaignId, Epoch, Seq, DeltaProcessed, DeltaSent, DeltaFailed, ReportedAt)
                VALUES
                    (@TenantId, @CampaignId, @Epoch, @Seq, @DeltaProcessed, @DeltaSent, @DeltaFailed, SYSUTCDATETIME())
                """,
                new
                {
                    campaign.TenantId,
                    campaign.CampaignId,
                    campaign.Epoch,
                    Seq = seq,
                    DeltaProcessed = deltaProcessed,
                    DeltaSent = deltaSent,
                    DeltaFailed = deltaFailed
                },
                ct);

            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_OSM_ExecCampaign
                SET ProcessedCount = @Processed, SentCount = @Sent, FailedCount = @Failed, UpdatedAt = SYSUTCDATETIME()
                WHERE TenantId = @TenantId AND CampaignId = @CampaignId
                """,
                new { campaign.TenantId, campaign.CampaignId, Processed = processed, Sent = sent, Failed = failed },
                ct);

            _log.LogInformation(
                "{EventType} TenantId={TenantId} CampaignId={CampaignId} Seq={Seq} Processed={Processed} Sent={Sent} Failed={Failed}",
                CampaignCheckpointEvent.EventType, campaign.TenantId, campaign.CampaignId, seq, processed, sent, failed);

            try
            {
                await _config.CheckpointAsync(tenantId, new CampaignCheckpointEvent(
                    campaign.TenantId, campaign.CampaignId, campaign.Epoch, seq, processed, sent, failed, "Running", DateTime.UtcNow), ct);
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Checkpoint publish failed for campaign {CampaignId}", campaign.CampaignId);
            }
        }

        var open = await db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1) FROM dbo.tbl_OSM_ExecBatch
            WHERE TenantId = @TenantId AND CampaignId = @CampaignId AND Status IN ('Pending', 'Claimed')
            """,
            new { campaign.TenantId, campaign.CampaignId },
            ct);
        if (open == 0)
        {
            var final = failed == 0 ? "Completed" : sent == 0 ? "Failed" : "Completed";
            if (failed > 0 && sent > 0) final = "Completed";
            if (failed > 0 && sent == 0) final = "Failed";
            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_OSM_ExecCampaign
                SET ActualState = @State, UpdatedAt = SYSUTCDATETIME(), CompletedAt = SYSUTCDATETIME()
                WHERE TenantId = @TenantId AND CampaignId = @CampaignId AND ActualState = 'Running'
                """,
                new { campaign.TenantId, campaign.CampaignId, State = final },
                ct);
            try
            {
                var seq = await db.ExecuteScalarAsync<long>(
                    "SELECT ISNULL(MAX(Seq), 0) FROM dbo.tbl_OSM_ExecCheckpoint WHERE TenantId = @TenantId AND CampaignId = @CampaignId",
                    new { campaign.TenantId, campaign.CampaignId }, ct);
                await _config.CheckpointAsync(tenantId, new CampaignCheckpointEvent(
                    campaign.TenantId, campaign.CampaignId, campaign.Epoch, Math.Max(1, seq), processed, sent, failed, final, DateTime.UtcNow), ct);
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Final checkpoint publish failed for campaign {CampaignId}", campaign.CampaignId);
            }
        }

        return true;
    }

    private sealed class CampaignRow
    {
        public string TenantId { get; set; } = string.Empty;
        public long CampaignId { get; set; }
        public int Epoch { get; set; }
        public long ProcessedCount { get; set; }
        public long SentCount { get; set; }
        public long FailedCount { get; set; }
        public long TotalTarget { get; set; }
    }

    private sealed class StatsRow
    {
        public long Processed { get; set; }
        public long Sent { get; set; }
        public long Failed { get; set; }
    }
}

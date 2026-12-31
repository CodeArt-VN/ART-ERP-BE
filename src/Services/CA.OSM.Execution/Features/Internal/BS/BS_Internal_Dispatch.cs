using CA.DAL;
using CA.OSM.Execution.Contracts;
using CA.OSM.Execution.Infrastructure;

namespace CA.OSM.Execution.Features.Internal;

public static partial class BS_Internal
{
    /// <summary>Dedupes and creates or refreshes an execution campaign from a dispatch event.</summary>
    /// <param name="db">Execution data access.</param>
    /// <param name="tenantId">Tenant key from <c>X-Tenant-Id</c>.</param>
    /// <param name="payload">Dispatch payload.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Ingest result, or an error message.</returns>
    public static async Task<(IngestAccepted? Accepted, string? Error)> Dispatch(
        IDataAccess db, string tenantId, DispatchCampaignEvent payload, CancellationToken ct)
    {
        if (payload.MessageId == Guid.Empty) return (null, "MessageId is required.");
        if (payload.CampaignId <= 0) return (null, "CampaignId is required.");
        if (string.IsNullOrWhiteSpace(payload.SnapshotJson)) return (null, "SnapshotJson is required.");

        return await OsmExecDb.InTransactionAsync(db, async () =>
        {
            var first = await TryAcceptAsync(db, tenantId, payload.MessageId, "Dispatch", ct);
            if (!first) return ((IngestAccepted?)new IngestAccepted(true, true), (string?)null);

            var existing = await db.QueryFirstOrDefaultAsync<DispatchCampaignState>(
                """
                SELECT Epoch, DesiredState, ActualState
                FROM dbo.tbl_OSM_ExecCampaign WITH (UPDLOCK, ROWLOCK)
                WHERE TenantId = @TenantId AND CampaignId = @CampaignId
                """,
                new { TenantId = tenantId, payload.CampaignId }, ct);

            if (existing is null)
            {
                await db.ExecuteAsync(
                    """
                    INSERT INTO dbo.tbl_OSM_ExecCampaign
                        (TenantId, CampaignId, Epoch, DesiredState, ActualState, SnapshotJson)
                    VALUES
                        (@TenantId, @CampaignId, @Epoch, 'Running', 'Planning', @SnapshotJson)
                    """,
                    new { TenantId = tenantId, payload.CampaignId, payload.Epoch, payload.SnapshotJson }, ct);
            }
            else if (existing.DesiredState != "Stopped" && payload.Epoch >= existing.Epoch)
            {
                await db.ExecuteAsync(
                    """
                    UPDATE dbo.tbl_OSM_ExecCampaign
                    SET Epoch = @Epoch,
                        DesiredState = 'Running',
                        ActualState = CASE WHEN ActualState IN ('Completed', 'Failed', 'Stopped') THEN ActualState ELSE 'Planning' END,
                        SnapshotJson = @SnapshotJson,
                        UpdatedAt = SYSUTCDATETIME()
                    WHERE TenantId = @TenantId AND CampaignId = @CampaignId
                    """,
                    new { TenantId = tenantId, payload.CampaignId, payload.Epoch, payload.SnapshotJson }, ct);
            }

            return ((IngestAccepted?)new IngestAccepted(true, false), (string?)null);
        }, ct);
    }

    private sealed class DispatchCampaignState
    {
        public int Epoch { get; set; }
        public string DesiredState { get; set; } = string.Empty;
        public string ActualState { get; set; } = string.Empty;
    }
}

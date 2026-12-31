using CA.DAL;
using CA.OSM.Execution.Contracts;
using CA.OSM.Execution.Infrastructure;

namespace CA.OSM.Execution.Features.Internal;

public static partial class BS_Internal
{
    /// <summary>Applies Pause, Resume or Stop to an execution campaign.</summary>
    /// <param name="db">Execution data access.</param>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="payload">Control payload.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Ingest result, or an error message.</returns>
    public static async Task<(IngestAccepted? Accepted, string? Error)> Control(
        IDataAccess db, string tenantId, CampaignControlEvent payload, CancellationToken ct)
    {
        if (payload.MessageId == Guid.Empty) return (null, "MessageId is required.");
        if (payload.CampaignId <= 0) return (null, "CampaignId is required.");
        var action = payload.Action?.Trim();
        if (action is not ("Pause" or "Resume" or "Stop")) return (null, "Action must be Pause, Resume or Stop.");

        return await OsmExecDb.InTransactionAsync(db, async () =>
        {
            var first = await TryAcceptAsync(db, tenantId, payload.MessageId, "Control", ct);
            if (!first) return ((IngestAccepted?)new IngestAccepted(true, true), (string?)null);

            var existing = await db.QueryFirstOrDefaultAsync<ControlCampaignState>(
                """
                SELECT Epoch, DesiredState, ActualState
                FROM dbo.tbl_OSM_ExecCampaign WITH (UPDLOCK, ROWLOCK)
                WHERE TenantId = @TenantId AND CampaignId = @CampaignId
                """,
                new { TenantId = tenantId, payload.CampaignId }, ct);
            if (existing is null) return ((IngestAccepted?)null, "Campaign was not found.");
            if (existing.DesiredState == "Stopped") return ((IngestAccepted?)new IngestAccepted(true, false), (string?)null);
            if (payload.Epoch < existing.Epoch) return ((IngestAccepted?)new IngestAccepted(true, false), (string?)null);

            var desired = action switch
            {
                "Pause" => "Paused",
                "Resume" => "Running",
                _ => "Stopped"
            };
            var actual = action switch
            {
                "Pause" => "Paused",
                "Resume" => existing.ActualState is "Planning" or "Queued" ? existing.ActualState : "Running",
                _ => "Stopped"
            };

            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_OSM_ExecCampaign
                SET Epoch = @Epoch,
                    DesiredState = @DesiredState,
                    ActualState = @ActualState,
                    UpdatedAt = SYSUTCDATETIME(),
                    CompletedAt = CASE WHEN @DesiredState = 'Stopped' THEN SYSUTCDATETIME() ELSE CompletedAt END
                WHERE TenantId = @TenantId AND CampaignId = @CampaignId
                """,
                new { TenantId = tenantId, payload.CampaignId, payload.Epoch, DesiredState = desired, ActualState = actual }, ct);

            if (action == "Pause")
            {
                await db.ExecuteAsync(
                    """
                    UPDATE dbo.tbl_OSM_ExecBatch
                    SET Status = 'Pending', LeaseOwner = NULL, LeaseUntil = NULL, UpdatedAt = SYSUTCDATETIME()
                    WHERE TenantId = @TenantId AND CampaignId = @CampaignId AND Status = 'Claimed'
                    """,
                    new { TenantId = tenantId, payload.CampaignId }, ct);
            }
            else if (action == "Stop")
            {
                await db.ExecuteAsync(
                    """
                    UPDATE dbo.tbl_OSM_ExecBatch
                    SET Status = 'Cancelled', LeaseOwner = NULL, LeaseUntil = NULL, UpdatedAt = SYSUTCDATETIME()
                    WHERE TenantId = @TenantId AND CampaignId = @CampaignId AND Status IN ('Pending', 'Claimed', 'Paused')
                    """,
                    new { TenantId = tenantId, payload.CampaignId }, ct);
            }

            return ((IngestAccepted?)new IngestAccepted(true, false), (string?)null);
        }, ct);
    }

    private sealed class ControlCampaignState
    {
        public int Epoch { get; set; }
        public string DesiredState { get; set; } = string.Empty;
        public string ActualState { get; set; } = string.Empty;
    }
}

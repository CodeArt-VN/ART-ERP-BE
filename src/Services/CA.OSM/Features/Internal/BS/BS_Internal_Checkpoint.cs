using CA.DAL;
using CA.OSM.Contracts;

namespace CA.OSM.Features.Internal;

public static partial class BS_Internal
{
    /// <summary>Applies a checkpoint from the execution plane onto the campaign header.</summary>
    /// <param name="db">Tenant data access.</param>
    /// <param name="checkpoint">Checkpoint payload.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Whether the checkpoint was applied.</returns>
    public static async Task<CheckpointAccepted> Checkpoint(IDataAccess db, CampaignCheckpointEvent checkpoint, CancellationToken ct)
    {
        if (checkpoint.Seq <= 0) return new CheckpointAccepted(false);

        var updated = await db.ExecuteAsync(
            """
            UPDATE dbo.tbl_OSM_Campaign
            SET LastCheckpointSeq = @Seq,
                SentCount = @Sent,
                FailedCount = @Failed,
                TotalTarget = CASE WHEN TotalTarget < @Processed THEN @Processed ELSE TotalTarget END,
                ActualState = @ActualState,
                CompletedDate = CASE WHEN @ActualState IN ('Completed', 'Failed', 'Stopped') THEN SYSUTCDATETIME() ELSE CompletedDate END,
                ModifiedDate = SYSUTCDATETIME()
            WHERE Id = @CampaignId AND IsDeleted = 0 AND Epoch = @Epoch AND LastCheckpointSeq < @Seq
            """,
            new
            {
                checkpoint.CampaignId,
                checkpoint.Epoch,
                checkpoint.Seq,
                checkpoint.Processed,
                checkpoint.Sent,
                checkpoint.Failed,
                ActualState = string.IsNullOrWhiteSpace(checkpoint.ActualState) ? "Running" : checkpoint.ActualState
            }, ct);
        return new CheckpointAccepted(updated > 0);
    }
}

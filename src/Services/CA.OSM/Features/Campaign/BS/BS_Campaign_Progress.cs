using CA.DAL;

namespace CA.OSM.Features.Campaign;

public static partial class BS_Campaign
{
    /// <summary>Reads campaign progress from the config plane header.</summary>
    /// <param name="db">Tenant data access.</param>
    /// <param name="id">Campaign id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Progress or null when unknown.</returns>
    public static Task<CampaignProgress?> Progress(IDataAccess db, int id, CancellationToken ct)
        => db.QueryFirstOrDefaultAsync<CampaignProgress>(
            """
            SELECT Id, Epoch, DesiredState, ActualState, LastCheckpointSeq, TotalTarget, SentCount, FailedCount, ScheduleTime, CompletedDate
            FROM dbo.tbl_OSM_Campaign
            WHERE Id = @Id AND IsDeleted = 0
            """,
            new { Id = id },
            ct,
            role: DbRole.ReadOnly);
}

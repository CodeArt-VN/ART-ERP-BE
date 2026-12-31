using CA.DAL;

namespace CA.OSM.Features.Campaign;

public static partial class BS_Campaign
{
    /// <summary>Reads one progress snapshot for SSE.</summary>
    /// <param name="db">Tenant data access.</param>
    /// <param name="id">Campaign id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The snapshot or null.</returns>
    public static async Task<CampaignStreamEvent?> StreamSnapshot(IDataAccess db, int id, CancellationToken ct)
    {
        var row = await Progress(db, id, ct);
        if (row is null) return null;
        return new CampaignStreamEvent(
            "progress",
            row.Id,
            row.TotalTarget,
            row.SentCount + row.FailedCount,
            row.SentCount,
            row.FailedCount,
            row.DesiredState,
            row.ActualState,
            DateTime.UtcNow);
    }
}

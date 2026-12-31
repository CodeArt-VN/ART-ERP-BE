using CA.DAL;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Inbox;

public static partial class BS_Inbox
{
    /// <summary>Marks one item or every item up to a watermark as read.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User id.</param>
    /// <param name="request">Target.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Items changed, or an error message.</returns>
    public static async Task<(int Updated, string? Error)> MarkRead(IDataAccess db, string userId, MarkReadRequest request, CancellationToken ct)
    {
        if ((request.Id is null) == (request.UpToId is null)) return (0, "Provide either Id or UpToId.");
        if (request.UpToId is long watermark)
        {
            return watermark <= 0 ? (0, "UpToId must be positive.") : (await MarkUpToAsync(db, userId, watermark, ct), null);
        }

        var updated = await db.ExecuteAsync(
            "UPDATE dbo.tbl_OSM_InAppInbox SET IsRead = 1, ReadAt = SYSUTCDATETIME() WHERE Id = @Id AND UserKey = @UserKey AND IsRead = 0",
            new { Id = request.Id!.Value, UserKey = userId }, ct);
        db.InvalidateCache(SqlHelpers.UnreadKey(userId));
        return (updated, null);
    }
}

using CA.DAL;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Inbox;

/// <summary>Business rules for the in-app inbox.</summary>
public static partial class BS_Inbox
{
    /// <summary>Marks the user's unread items up to <paramref name="watermark"/> as read in bounded chunks.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User id.</param>
    /// <param name="watermark">Highest item id to mark.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Items changed.</returns>
    public static async Task<int> MarkUpToAsync(IDataAccess db, string userId, long watermark, CancellationToken ct)
    {
        const int chunk = 2000;
        var total = 0;
        try
        {
            while (true)
            {
                var updated = await db.ExecuteAsync(
                    """
                    UPDATE TOP (@Chunk) dbo.tbl_OSM_InAppInbox WITH (ROWLOCK)
                    SET IsRead = 1, ReadAt = SYSUTCDATETIME()
                    WHERE UserKey = @UserKey AND IsRead = 0 AND Id <= @Watermark
                    """,
                    new { Chunk = chunk, UserKey = userId, Watermark = watermark }, ct);
                total += updated;
                if (updated < chunk) return total;
            }
        }
        finally
        {
            db.InvalidateCache(SqlHelpers.UnreadKey(userId));
        }
    }
}

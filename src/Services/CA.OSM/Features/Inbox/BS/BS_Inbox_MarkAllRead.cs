using CA.DAL;

namespace CA.OSM.Features.Inbox;

public static partial class BS_Inbox
{
    /// <summary>Marks every item the user has received so far as read.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Items changed.</returns>
    public static async Task<int> MarkAllRead(IDataAccess db, string userId, CancellationToken ct)
    {
        var watermark = await db.ExecuteScalarAsync<long?>(
            "SELECT MAX(Id) FROM dbo.tbl_OSM_InAppInbox WHERE UserKey = @UserKey", new { UserKey = userId }, ct);
        return watermark is long id ? await MarkUpToAsync(db, userId, id, ct) : 0;
    }
}

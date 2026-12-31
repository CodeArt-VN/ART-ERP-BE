using CA.DAL;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Inbox;

public static partial class BS_Inbox
{
    /// <summary>Reads one keyset page of the user's inbox.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User id.</param>
    /// <param name="beforeId">Return items older than this id.</param>
    /// <param name="limit">Page size, 1-100.</param>
    /// <param name="unreadOnly">Only unread items.</param>
    /// <param name="cacheSeconds">Lifetime of the cached unread count.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The page.</returns>
    public static async Task<InboxPage> GetMy(IDataAccess db, string userId, long? beforeId, int? limit, bool unreadOnly, int cacheSeconds, CancellationToken ct)
    {
        var take = Math.Clamp(limit ?? 20, 1, 100);
        var filter = unreadOnly ? " AND IsRead = 0" : string.Empty;
        var items = await db.QueryAsync<InboxItem>(
            $"""
            SELECT TOP (@Take) Id, CampaignId, Title, Body, ClickAction, IsRead, ReadAt, CreatedDate
            FROM dbo.tbl_OSM_InAppInbox
            WHERE UserKey = @UserKey AND Id < @Before{filter}
            ORDER BY Id DESC
            """,
            new { Take = take + 1, UserKey = userId, Before = beforeId ?? long.MaxValue }, ct, role: DbRole.ReadOnly);

        var unread = await db.QueryFirstOrDefaultCachedAsync<int>(
            SqlHelpers.UnreadKey(userId),
            "SELECT COUNT(1) FROM dbo.tbl_OSM_InAppInbox WHERE UserKey = @UserKey AND IsRead = 0",
            new { UserKey = userId },
            TimeSpan.FromSeconds(Math.Max(1, cacheSeconds)),
            DbRole.ReadOnly,
            ct);

        if (items.Count <= take) return new InboxPage(items, unread, null);
        var page = items.Take(take).ToList();
        return new InboxPage(page, unread, page[^1].Id);
    }
}

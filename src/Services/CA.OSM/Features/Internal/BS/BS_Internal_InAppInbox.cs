using CA.DAL;
using CA.OSM.Contracts;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Internal;

public static partial class BS_Internal
{
    /// <summary>Writes in-app inbox rows for delivered INAPP recipients.</summary>
    /// <param name="db">Tenant data access.</param>
    /// <param name="items">Inbox rows.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Rows written, or an error message.</returns>
    public static async Task<(InAppInboxAccepted? Accepted, string? Error)> WriteInAppInbox(
        IDataAccess db, IReadOnlyList<InAppInboxWrite>? items, CancellationToken ct)
    {
        var rows = items ?? [];
        if (rows.Count is 0 or > 5000) return (null, "Items must contain 1-5000 rows.");

        var written = 0;
        foreach (var item in rows)
        {
            var userKey = item.UserKey?.Trim() ?? string.Empty;
            if (userKey.Length is 0 or > 128) return (null, "Each UserKey must be 1-128 characters.");
            if (item.CampaignId <= 0) return (null, "CampaignId is required.");
            var title = SqlHelpers.Truncate(item.Title?.Trim(), 300);
            if (string.IsNullOrWhiteSpace(title)) return (null, "Title is required.");

            try
            {
                written += await db.ExecuteAsync(
                    """
                    INSERT INTO dbo.tbl_OSM_InAppInbox (UserKey, CampaignId, Title, Body, ClickAction)
                    VALUES (@UserKey, @CampaignId, @Title, @Body, @ClickAction)
                    """,
                    new
                    {
                        UserKey = userKey,
                        item.CampaignId,
                        Title = title,
                        Body = SqlHelpers.Truncate(item.Body, 500),
                        ClickAction = SqlHelpers.Truncate(item.ClickAction, 300)
                    }, ct);
            }
            catch (Exception ex) when (SqlHelpers.IsDuplicateKey(ex))
            {
                // Unique campaign+user: already written.
            }

            db.InvalidateCache(SqlHelpers.UnreadKey(userKey));
        }

        return (new InAppInboxAccepted(written), null);
    }
}

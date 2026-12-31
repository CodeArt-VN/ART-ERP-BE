using CA.DAL;

namespace CA.OSM.Features.Subscription;

public static partial class BS_Subscription
{
    /// <summary>Reads stored preferences of one user for the execution plane.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userKey">User key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Preferences. Combinations not listed are enabled.</returns>
    public static async Task<PreferencesResponse> GetPreferencesForUser(IDataAccess db, string userKey, CancellationToken ct)
    {
        var sub = await db.QueryFirstOrDefaultAsync<DispatchSubRow>(
            "SELECT Id, PreferredLang FROM dbo.tbl_OSM_Subscriber WHERE UserKey = @UserKey AND IsDeleted = 0",
            new { UserKey = userKey }, ct);
        if (sub is null) return new PreferencesResponse("vi", []);

        var items = await db.QueryAsync<PreferenceResponse>(
            """
            SELECT p.IDCategory, c.Code AS CategoryCode, p.ChannelCode, p.IsEnabled
            FROM dbo.tbl_OSM_SubscriberPref p
            INNER JOIN dbo.tbl_OSM_Category c ON c.Id = p.IDCategory AND c.IsDeleted = 0
            WHERE p.SubscriberId = @Id
            ORDER BY p.IDCategory, p.ChannelCode
            """,
            new { sub.Id }, ct);
        return new PreferencesResponse(sub.PreferredLang, items);
    }

    private sealed class DispatchSubRow
    {
        public long Id { get; set; }
        public string PreferredLang { get; set; } = "vi";
    }
}

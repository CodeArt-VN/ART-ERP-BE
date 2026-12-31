using CA.DAL;

namespace CA.OSM.Features.Subscription;

public static partial class BS_Subscription
{
    /// <summary>Reads the stored preferences of the user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User id.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Preferences.</returns>
    public static async Task<PreferencesResponse> GetPreferences(IDataAccess db, string userId, CancellationToken ct)
    {
        var sub = await db.QueryFirstOrDefaultAsync<SubRow>(
            "SELECT Id, PreferredLang FROM dbo.tbl_OSM_Subscriber WHERE UserKey = @UserKey AND IsDeleted = 0",
            new { UserKey = userId }, ct);
        if (sub is null) return new PreferencesResponse("vi", []);

        var items = await db.QueryAsync<PreferenceResponse>(
            """
            SELECT d.IDCategory, c.Code AS CategoryCode, d.ChannelCode, d.IsEnabled
            FROM dbo.tbl_OSM_SubscriberPref d
            INNER JOIN dbo.tbl_OSM_Category c ON c.Id = d.IDCategory AND c.IsDeleted = 0
            WHERE d.SubscriberId = @Id
            ORDER BY c.Sort, d.IDCategory, d.ChannelCode
            """,
            new { sub.Id }, ct);
        return new PreferencesResponse(sub.PreferredLang, items);
    }

    private sealed class SubRow
    {
        public long Id { get; set; }
        public string PreferredLang { get; set; } = "vi";
    }
}

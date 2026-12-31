using CA.DAL;
using Dapper;

namespace CA.OSM.Features.Subscription;

public static partial class BS_Subscription
{
    /// <summary>Loads one page of subscribers for an execution audience.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="audienceType">1 DirectUsers, 2 AllActive, 3 SegmentQuery.</param>
    /// <param name="audienceJson">Audience JSON.</param>
    /// <param name="cursor">Exclusive id cursor.</param>
    /// <param name="from">Inclusive start id.</param>
    /// <param name="to">Inclusive end id.</param>
    /// <param name="limit">Page size.</param>
    /// <param name="idCategory">Category used for opt-out.</param>
    /// <param name="channel">Channel used for opt-out.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The page.</returns>
    public static async Task<SubscriberDispatchPage> GetSubscribers(
        IDataAccess db,
        byte audienceType,
        string? audienceJson,
        string? cursor,
        string? from,
        string? to,
        int limit,
        int idCategory,
        string? channel,
        CancellationToken ct)
    {
        var size = Math.Clamp(limit, 1, 10000);
        var parameters = new DynamicParameters();
        parameters.Add("Limit", size + 1);
        parameters.Add("Cursor", long.TryParse(cursor, out var cursorId) ? cursorId : 0L);
        parameters.Add("FromId", long.TryParse(from, out var fromId) ? fromId : 0L);
        parameters.Add("ToId", long.TryParse(to, out var toId) ? toId : long.MaxValue);
        parameters.Add("Category", idCategory);
        parameters.Add("Channel", string.IsNullOrWhiteSpace(channel) ? null : channel.Trim().ToUpperInvariant());

        var fromSql = "dbo.tbl_OSM_Subscriber s";
        var where = "s.IsDisabled = 0 AND s.IsDeleted = 0 AND s.Id > @Cursor AND s.Id >= @FromId AND s.Id <= @ToId";

        switch (audienceType)
        {
            case 1:
                parameters.Add("Audience", audienceJson ?? "[]");
                fromSql = "OPENJSON(@Audience) WITH (UserKey NVARCHAR(128) '$') a INNER JOIN dbo.tbl_OSM_Subscriber s ON s.UserKey = a.UserKey";
                break;
            case 3:
                ApplySegment(audienceJson, parameters, ref where);
                break;
        }

        var rows = await db.QueryAsync<SubscriberDispatchRow>(
            $"""
            SELECT TOP (@Limit) s.Id, s.UserKey, s.Email, s.Phone, s.PreferredLang,
                   CAST(ISNULL(p.IsEnabled, 1) AS BIT) AS IsEnabled
            FROM {fromSql}
            LEFT JOIN dbo.tbl_OSM_SubscriberPref p
                ON p.SubscriberId = s.Id AND p.IDCategory = @Category AND p.ChannelCode = @Channel
            WHERE {where}
            ORDER BY s.Id
            """,
            parameters,
            ct,
            role: DbRole.ReadOnly);

        var hasMore = rows.Count > size;
        var items = hasMore ? rows.Take(size).ToList() : rows.ToList();
        var next = hasMore ? items[^1].Id.ToString() : null;
        return new SubscriberDispatchPage(items, next, hasMore);
    }

    private static void ApplySegment(string? audienceJson, DynamicParameters parameters, ref string where)
    {
        if (string.IsNullOrWhiteSpace(audienceJson)) return;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(audienceJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("PreferredLang", out var lang) && lang.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                parameters.Add("Lang", lang.GetString());
                where += " AND s.PreferredLang = @Lang";
            }
            if (root.TryGetProperty("HasEmail", out var email) && email.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False)
                where += email.GetBoolean() ? " AND s.Email IS NOT NULL" : " AND s.Email IS NULL";
            if (root.TryGetProperty("HasPhone", out var phone) && phone.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False)
                where += phone.GetBoolean() ? " AND s.Phone IS NOT NULL" : " AND s.Phone IS NULL";
            if (root.TryGetProperty("Platform", out var platform) && platform.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                parameters.Add("Platform", platform.GetString());
                where += " AND EXISTS (SELECT 1 FROM dbo.tbl_OSM_DeviceEndpoint d WHERE d.SubscriberId = s.Id AND d.IsActive = 1 AND d.Platform = @Platform)";
            }
        }
        catch (System.Text.Json.JsonException)
        {
        }
    }
}

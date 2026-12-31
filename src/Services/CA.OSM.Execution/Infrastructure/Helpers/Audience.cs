using System.Text.Json;
using CA.OSM.Execution.Contracts;
using Dapper;

namespace CA.OSM.Execution.Infrastructure.Helpers;

/// <summary>Builds the SQL filter that selects the recipients of a notification from <c>tbl_OSM_UserSubscription s</c>.</summary>
public static class Audience
{
    /// <summary>Serializes the audience stored in <c>tbl_OSM_Notification.AudienceJson</c>.</summary>
    /// <param name="request">Normalized request.</param>
    /// <returns>JSON or null for AllActive.</returns>
    public static string? Serialize(NotificationRequestedEvent request) => request.AudienceType switch
    {
        AudienceType.DirectUsers => JsonSerializer.Serialize(request.TargetUserIds ?? [], SqlHelpers.Json),
        AudienceType.SegmentQuery => JsonSerializer.Serialize(request.Segment, SqlHelpers.Json),
        _ => null
    };

    /// <summary>Returns the FROM clause and WHERE predicate for an audience, adding parameters to <paramref name="parameters"/>.</summary>
    /// <param name="type">Audience type.</param>
    /// <param name="audienceJson">Stored audience.</param>
    /// <param name="parameters">Parameter bag.</param>
    /// <returns>FROM source aliased <c>s</c> and a predicate.</returns>
    public static (string From, string Where) Build(AudienceType type, string? audienceJson, DynamicParameters parameters)
    {
        const string table = "dbo.tbl_OSM_UserSubscription s";
        var where = "s.IsDisabled = 0 AND s.IsDeleted = 0";
        switch (type)
        {
            case AudienceType.DirectUsers:
                parameters.Add("Audience", audienceJson ?? "[]");
                return ($"OPENJSON(@Audience) WITH (IDUser NVARCHAR(100) '$') a INNER JOIN {table} ON s.IDUser = a.IDUser", where);
            case AudienceType.SegmentQuery:
                var segment = JsonSerializer.Deserialize<AudienceSegment>(audienceJson ?? "{}", SqlHelpers.Json) ?? new AudienceSegment();
                if (segment.PreferredLang is not null)
                {
                    parameters.Add("Lang", SqlHelpers.Ansi(segment.PreferredLang, 10));
                    where += " AND s.PreferredLang = @Lang";
                }
                if (segment.HasEmail is { } email) where += email ? " AND s.Email IS NOT NULL" : " AND s.Email IS NULL";
                if (segment.HasPhone is { } phone) where += phone ? " AND s.Phone IS NOT NULL" : " AND s.Phone IS NULL";
                if (segment.Platform is not null)
                {
                    parameters.Add("Platform", SqlHelpers.Ansi(segment.Platform, 20));
                    where += " AND EXISTS (SELECT 1 FROM dbo.tbl_OSM_UserDevice d WHERE d.IDUserSubscription = s.Id AND d.IsActive = 1 AND d.Platform = @Platform)";
                }
                return (table, where);
            case AudienceType.AllActive:
                return (table, where);
            default:
                throw new InvalidOperationException($"Unknown audience type {type}.");
        }
    }
}

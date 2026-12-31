using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CA.Auth;
using CA.DAL;
using Dapper;
using Microsoft.Data.SqlClient;

namespace CA.OSM.Execution.Infrastructure.Helpers;

/// <summary>Shared SQL, hashing and request helpers for CA.OSM.Execution.</summary>
public static class SqlHelpers
{
    /// <summary>Cache key of active channels.</summary>
    public const string ChannelCacheKey = "osm:channels";

    /// <summary>Cache key of active categories.</summary>
    public const string CategoryCacheKey = "osm:categories";

    /// <summary>Cache prefix of templates.</summary>
    public const string TemplateCachePrefix = "osm:templates:";

    /// <summary>Cache prefix of unread inbox counts.</summary>
    public const string UnreadCachePrefix = "osm:unread:";

    /// <summary>Serializer options for stored payloads.</summary>
    public static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Returns the cache key of a user's unread count.</summary>
    /// <param name="userId">User id.</param>
    /// <returns>The cache key.</returns>
    public static string UnreadKey(string userId) => UnreadCachePrefix + userId;

    /// <summary>Wraps a value as a VARCHAR parameter so VARCHAR indexes are seeked.</summary>
    /// <param name="value">Value.</param>
    /// <param name="length">Column length.</param>
    /// <returns>The ANSI parameter.</returns>
    public static DbString Ansi(string? value, int length) => new() { Value = value, IsAnsi = true, Length = length };

    /// <summary>Whether <paramref name="ex"/> is a unique key violation.</summary>
    /// <param name="ex">Exception.</param>
    /// <returns>True for SQL errors 2601 and 2627.</returns>
    public static bool IsDuplicateKey(Exception ex) => ex is SqlException { Number: 2601 or 2627 };

    /// <summary>Truncates text to a column length.</summary>
    /// <param name="value">Text.</param>
    /// <param name="max">Maximum length.</param>
    /// <returns>The truncated text.</returns>
    public static string? Truncate(string? value, int max) => value is { } v && v.Length > max ? v[..max] : value;

    /// <summary>Computes the SHA-256 of a device token.</summary>
    /// <param name="token">Device token.</param>
    /// <returns>32-byte hash.</returns>
    public static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    /// <summary>Derives a stable request id from the idempotency pair.</summary>
    /// <param name="sourceService">Source service.</param>
    /// <param name="idempotencyKey">Idempotency key.</param>
    /// <returns>A deterministic GUID.</returns>
    public static Guid RequestIdOf(string sourceService, string idempotencyKey)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sourceService.ToUpperInvariant() + "\n" + idempotencyKey.ToUpperInvariant()));
        return new Guid(hash.AsSpan(0, 16));
    }

    /// <summary>Returns the signed-in user id.</summary>
    /// <param name="user">Principal.</param>
    /// <returns>User id or null.</returns>
    public static string? UserIdOf(ClaimsPrincipal user)
    {
        var id = user.GetUserId() ?? user.FindFirst(ClaimsNames.NameId)?.Value;
        return string.IsNullOrWhiteSpace(id) || id.Length > 100 ? null : id;
    }

    /// <summary>Returns the audit name of the caller.</summary>
    /// <param name="user">Principal.</param>
    /// <returns>User name, user id or <c>system</c>.</returns>
    public static string ActorOf(ClaimsPrincipal user)
        => Truncate(user.Identity?.Name ?? user.GetUserName() ?? UserIdOf(user) ?? "system", 100)!;

    /// <summary>Loads active channels from cache.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Active channels.</returns>
    public static Task<IReadOnlyList<ChannelRow>> GetChannelsAsync(this IDataAccess db, CancellationToken ct)
        => db.QueryCachedAsync<ChannelRow>(
            ChannelCacheKey,
            "SELECT Id, Code, MaxConcurrency, RateLimitPerSec FROM dbo.tbl_OSM_Channel WHERE IsDeleted = 0 AND IsDisabled = 0",
            ttl: TimeSpan.FromSeconds(30),
            cancellationToken: ct);

    /// <summary>Loads active categories from cache.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Active categories.</returns>
    public static Task<IReadOnlyList<CategoryRow>> GetCategoriesAsync(this IDataAccess db, CancellationToken ct)
        => db.QueryCachedAsync<CategoryRow>(
            CategoryCacheKey,
            "SELECT Id, Code, Sound, Importance, Lights, LightColor, Vibration, Icon FROM dbo.tbl_OSM_Category WHERE IsDeleted = 0 AND IsDisabled = 0",
            ttl: TimeSpan.FromSeconds(30),
            cancellationToken: ct);

    /// <summary>Loads the active templates of one code from cache.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="code">Template code.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Templates across channels and languages.</returns>
    public static Task<IReadOnlyList<TemplateRow>> GetTemplatesAsync(this IDataAccess db, string code, CancellationToken ct)
        => db.QueryCachedAsync<TemplateRow>(
            TemplateCachePrefix + code.ToUpperInvariant(),
            """
            SELECT Id, IDCategory, ChannelCode, Code, Lang, Subject, Body
            FROM dbo.tbl_OSM_Template
            WHERE Code = @Code AND IsDeleted = 0 AND IsDisabled = 0
            ORDER BY Id
            """,
            new { Code = Ansi(code, 100) },
            ttl: TimeSpan.FromSeconds(60),
            cancellationToken: ct);
}

/// <summary>Active channel settings.</summary>
public sealed class ChannelRow
{
    /// <summary>Channel id.</summary>
    public int Id { get; set; }

    /// <summary>Channel code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Maximum concurrent batches.</summary>
    public int MaxConcurrency { get; set; }

    /// <summary>Maximum sends per second.</summary>
    public int RateLimitPerSec { get; set; }
}

/// <summary>Active category settings.</summary>
public sealed class CategoryRow
{
    /// <summary>Category id.</summary>
    public int Id { get; set; }

    /// <summary>Category code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Notification sound.</summary>
    public string? Sound { get; set; }

    /// <summary>Importance from 1 to 5.</summary>
    public byte Importance { get; set; }

    /// <summary>Whether lights are used.</summary>
    public bool Lights { get; set; }

    /// <summary>Light color.</summary>
    public string? LightColor { get; set; }

    /// <summary>Whether vibration is used.</summary>
    public bool Vibration { get; set; }

    /// <summary>Icon.</summary>
    public string? Icon { get; set; }
}

/// <summary>Active template content.</summary>
public sealed class TemplateRow
{
    /// <summary>Template id.</summary>
    public int Id { get; set; }

    /// <summary>Category id.</summary>
    public int IDCategory { get; set; }

    /// <summary>Channel code.</summary>
    public string ChannelCode { get; set; } = string.Empty;

    /// <summary>Template code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Language.</summary>
    public string Lang { get; set; } = "vi";

    /// <summary>Subject.</summary>
    public string? Subject { get; set; }

    /// <summary>Body.</summary>
    public string Body { get; set; } = string.Empty;
}

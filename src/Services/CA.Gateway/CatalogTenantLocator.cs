using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;

namespace CA.Gateway;

/// <summary>
/// On-demand cached tenant host → tenantId resolver.
/// First request for a new host queries DB, then caches the result.
/// Subsequent requests hit the cache (in-memory dictionary lookup).
/// Cache entries expire after N minutes (default 30).
/// </summary>
public sealed class CatalogTenantLocator : ITenantLocator
{
    private const string CacheKeyPrefix = "tenant_host_";
    private readonly string? _catalogConnection;
    private readonly IMemoryCache _cache;
    private readonly TimeSpan _cacheDuration;

    public CatalogTenantLocator(IConfiguration configuration, IMemoryCache cache)
    {
        _catalogConnection = configuration.GetConnectionString("TenantManagement")
            ?? configuration.GetConnectionString("Catalog");
        _cache = cache;
        _cacheDuration = TimeSpan.FromMinutes(configuration.GetValue<int>("Gateway:TenantCacheMinutes", 30));
    }

    public async Task<int?> ResolveAsync(string host)
    {
        if (string.IsNullOrWhiteSpace(_catalogConnection))
        {
            return null;
        }

        var normalized = NormalizeHost(host);
        if (IsLocalOrInvalid(normalized))
        {
            return null;
        }

        var cacheKey = CacheKeyPrefix + normalized;

        // Try cache first
        if (_cache.TryGetValue(cacheKey, out int? cachedTenantId))
        {
            return cachedTenantId;
        }

        // Cache miss: query DB
        var tenantId = await QueryDbAsync(normalized).ConfigureAwait(false);

        // Store in cache with sliding expiration
        var cacheOptions = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = _cacheDuration,
            SlidingExpiration = TimeSpan.FromMinutes(5),
            Priority = CacheItemPriority.Low
        };
        _cache.Set(cacheKey, tenantId, cacheOptions);

        return tenantId;
    }

    private static bool IsLocalOrInvalid(string host)
    {
        if (string.IsNullOrWhiteSpace(host) || host.Length > 253)
        {
            return true;
        }

        if (host == "localhost" || host == "127.0.0.1" || host.EndsWith(".localhost", StringComparison.Ordinal))
        {
            return true;
        }

        var labels = host.Split('.');
        return labels.Length < 2;
    }

    private async Task<int?> QueryDbAsync(string host)
    {
        using var conn = new SqlConnection(_catalogConnection);
        await conn.OpenAsync().ConfigureAwait(false);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT TOP 1 t.Id
FROM dbo.TenantHost h
INNER JOIN dbo.Tenant t ON t.Id = h.TenantId AND t.IsDeleted = 0
WHERE h.HostName = @host AND t.Status = 1
ORDER BY h.IsPrimary DESC, h.Id";
        cmd.Parameters.AddWithValue("@host", host);

        var result = await cmd.ExecuteScalarAsync().ConfigureAwait(false);
        return result != null ? Convert.ToInt32(result) : null;
    }

    private static string NormalizeHost(string? raw)
    {
        var value = (raw ?? string.Empty).Trim().ToLowerInvariant();

        if (value.StartsWith("https://", StringComparison.Ordinal))
        {
            value = value[8..];
        }
        else if (value.StartsWith("http://", StringComparison.Ordinal))
        {
            value = value[7..];
        }

        var slash = value.IndexOf('/');
        if (slash >= 0)
        {
            value = value[..slash];
        }

        var colon = value.LastIndexOf(':');
        if (colon > 0 && value.IndexOf(']') < 0)
        {
            value = value[..colon];
        }

        return value.Trim().TrimEnd('.');
    }

}

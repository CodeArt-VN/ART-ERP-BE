using CA.DAL;
using StackExchange.Redis;

namespace CA.OSM.Execution.Infrastructure.Helpers;

/// <summary>Distributed rate limiter using Redis, with <c>tbl_OSM_RateLimitCounter</c> as fallback.</summary>
public sealed class DistributedRateLimiter
{
    private readonly OsmExecDb _db;
    private readonly IConnectionMultiplexer? _redis;
    private readonly int _rateLimitPerSec;

    /// <summary>Creates the rate limiter.</summary>
    /// <param name="db">Execution data access factory.</param>
    /// <param name="redis">Optional Redis multiplexer.</param>
    /// <param name="options">Service options.</param>
    public DistributedRateLimiter(OsmExecDb db, IConnectionMultiplexer? redis, Microsoft.Extensions.Options.IOptions<OsmExecOptions> options)
    {
        _db = db;
        _redis = redis;
        _rateLimitPerSec = Math.Max(1, options.Value.SendsPerBatch * 10);
    }

    /// <summary>Waits until a send is allowed for <paramref name="key"/>.</summary>
    /// <param name="key">Rate limit key: <c>osm:{tenantId}:{channel}:{provider}</c>.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task WaitAsync(string key, CancellationToken ct)
    {
        while (!await IsAllowedAsync(key, ct))
            await Task.Delay(20, ct);
    }

    /// <summary>Checks if a request is allowed for the given key.</summary>
    /// <param name="key">Rate limit key: osm:{tenantId}:{channel}:{provider}.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True if allowed, false if rate limited.</returns>
    public async Task<bool> IsAllowedAsync(string key, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key)) return true;

        var window = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        var windowKey = $"{key}:{window}";

        if (_redis is not null)
        {
            try
            {
                var db = _redis.GetDatabase();
                var count = await db.StringIncrementAsync(windowKey);
                if (count == 1) await db.KeyExpireAsync(windowKey, TimeSpan.FromSeconds(2));
                return count <= _rateLimitPerSec;
            }
            catch
            {
                // Fall back to SQL.
            }
        }

        return await TrySqlAsync(key, ct);
    }

    private async Task<bool> TrySqlAsync(string key, CancellationToken ct)
    {
        var parts = key.Split(':');
        if (parts.Length < 4) return true;
        var tenantId = parts[1];
        var channelCode = parts[2];
        var provider = parts[3];
        var windowStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, DateTime.UtcNow.Day,
            DateTime.UtcNow.Hour, DateTime.UtcNow.Minute, DateTime.UtcNow.Second, DateTimeKind.Utc);

        await using var scope = _db.Open(tenantId);
        var count = await scope.Db.ExecuteScalarAsync<int>(
            """
            MERGE dbo.tbl_OSM_RateLimitCounter WITH (HOLDLOCK) AS target
            USING (SELECT @TenantId TenantId, @ChannelCode ChannelCode, @Provider Provider, @WindowStart WindowStart) AS source
            ON target.TenantId = source.TenantId
               AND target.ChannelCode = source.ChannelCode
               AND target.Provider = source.Provider
               AND target.WindowStart = source.WindowStart
            WHEN MATCHED THEN UPDATE SET CallCount = target.CallCount + 1
            WHEN NOT MATCHED THEN INSERT (TenantId, ChannelCode, Provider, WindowStart, CallCount)
                VALUES (@TenantId, @ChannelCode, @Provider, @WindowStart, 1)
            OUTPUT INSERTED.CallCount;
            """,
            new { TenantId = tenantId, ChannelCode = channelCode, Provider = provider, WindowStart = windowStart },
            ct);
        return count <= _rateLimitPerSec;
    }
}

using System.Collections.Concurrent;

namespace CA.Gateway;

/// <summary>
/// Simple sliding-window rate limiter per-IP + per-TenantId.
/// Returns 429 with a JSON body when the limit is exceeded.
/// Skips /health endpoint.
/// </summary>
public sealed class RateLimitMiddleware
{
    private readonly RequestDelegate _next;
    private readonly RateLimitConfig _config;
    private readonly ILogger<RateLimitMiddleware> _logger;

    /// <summary>
    /// Key: "{clientIp}|{tenantId}". Value: list of request timestamps (Unix ms).
    /// </summary>
    private readonly ConcurrentDictionary<string, List<long>> _windows = new();

    public RateLimitMiddleware(RequestDelegate next, IConfiguration configuration, ILogger<RateLimitMiddleware> logger)
    {
        _next = next;
        _config = configuration.GetSection("Gateway:RateLimit").Get<RateLimitConfig>() ?? new();
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Skip health check
        if (context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        // Extract client IP (respect X-Forwarded-For behind reverse proxy)
        var clientIp = context.Connection.RemoteIpAddress?.ToString()
            ?? context.Request.Headers["X-Forwarded-For"].FirstOrDefault()
            ?? "unknown";

        // Extract TenantId (fall back to "anonymous")
        var tenantId = context.Request.Headers["TenantId"].FirstOrDefault() ?? "anonymous";

        var partitionKey = $"{clientIp}|{tenantId}";

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var windowMs = TimeSpan.Parse(_config.Period).TotalMilliseconds;
        var maxPermits = _config.PermitsPerPeriod;

        var requests = _windows.GetOrAdd(partitionKey, _ => new List<long>());

        bool exceeded = false;
        int retrySeconds = 1;

        lock (requests)
        {
            // Remove expired entries outside the sliding window
            var cutoff = now - windowMs;
            while (requests.Count > 0 && requests[0] < cutoff)
            {
                requests.RemoveAt(0);
            }

            if (requests.Count >= maxPermits)
            {
                exceeded = true;
                var retryAfter = (requests[0] + windowMs - now) / 1000;
                retrySeconds = Math.Max(1, (int)retryAfter);

                _logger.LogWarning("Rate limit exceeded for partition {Partition}", partitionKey);
            }
            else
            {
                requests.Add(now);
            }
        }

        if (exceeded)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers["Retry-After"] = retrySeconds.ToString();
            await context.Response.WriteAsJsonAsync(new
            {
                error = "rate_limit_exceeded",
                message = $"Rate limit exceeded ({maxPermits} requests/{_config.Period}).",
                limit = maxPermits,
                period = _config.Period,
                retry_after = retrySeconds
            });
            return;
        }

        await _next(context);
    }
}

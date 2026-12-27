using System.Net.Http.Headers;
using System.Security.Cryptography.X509Certificates;

namespace CA.Gateway;

/// <summary>
/// Forwards the current request to the selected upstream and copies the response back.
/// Adds TenantId + TraceId headers before proxying.
/// </summary>
public sealed class ReverseProxyMiddleware
{
    private static readonly HashSet<string> HopByHop = new(StringComparer.OrdinalIgnoreCase)
    {
        "Connection", "Keep-Alive", "Proxy-Authenticate", "Proxy-Authorization",
        "TE", "Trailers", "Transfer-Encoding", "Upgrade", "Host",
        "traceparent", "tracestate", "baggage"
    };

    private readonly RequestDelegate _next;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly RouteTable _routes;
    private readonly ITenantLocator _tenantLocator;
    private readonly string _newBeBaseUrl;
    private readonly string _oldBeBaseUrl;
    private readonly string _pmBeBaseUrl;
    private readonly string _masterDataBeBaseUrl;
    private readonly string _crmBeBaseUrl;
    private readonly ILogger<ReverseProxyMiddleware> _logger;

    public ReverseProxyMiddleware(
        RequestDelegate next,
        IHttpClientFactory httpClientFactory,
        RouteTable routes,
        ITenantLocator tenantLocator,
        IConfiguration configuration,
        ILogger<ReverseProxyMiddleware> logger)
    {
        _next = next;
        _httpClientFactory = httpClientFactory;
        _routes = routes;
        _tenantLocator = tenantLocator;
        _logger = logger;
        _newBeBaseUrl = (configuration["Gateway:NewBeBaseUrl"] ?? string.Empty).TrimEnd('/');
        _oldBeBaseUrl = (configuration["Gateway:OldBeBaseUrl"] ?? string.Empty).TrimEnd('/');
        _pmBeBaseUrl = (configuration["Gateway:PmBeBaseUrl"] ?? string.Empty).TrimEnd('/');
        _masterDataBeBaseUrl = (configuration["Gateway:MasterDataBeBaseUrl"] ?? string.Empty).TrimEnd('/');
        _crmBeBaseUrl = (configuration["Gateway:CrmBeBaseUrl"] ?? string.Empty).TrimEnd('/');
        if (string.IsNullOrWhiteSpace(_newBeBaseUrl))
        {
            throw new InvalidOperationException("Gateway:NewBeBaseUrl is not configured.");
        }
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Handle CORS preflight (OPTIONS) before proxying
        if (HttpMethods.IsOptions(context.Request.Method))
        {
            // Build the list of allowed headers from the request
            var requestedHeaders = context.Request.Headers.TryGetValue("Access-Control-Request-Headers", out var acrHeaders)
                ? acrHeaders.ToString()
                : string.Empty;

            context.Response.StatusCode = StatusCodes.Status204NoContent;
            context.Response.Headers.Append("Access-Control-Allow-Origin", context.Request.Headers["Origin"].ToString());
            context.Response.Headers.Append("Access-Control-Allow-Methods", context.Request.Headers.TryGetValue("Access-Control-Request-Method", out var m) ? m.ToString() : "GET, POST, PUT, DELETE, OPTIONS");
            if (!string.IsNullOrWhiteSpace(requestedHeaders))
            {
                context.Response.Headers.Append("Access-Control-Allow-Headers", requestedHeaders);
            }
            context.Response.Headers.Append("Access-Control-Allow-Credentials", "true");
            await context.Response.CompleteAsync();
            return;
        }

        if (context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase)
            && HttpMethods.IsGet(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status200OK;
            await context.Response.WriteAsJsonAsync(new { status = "ok", role = "gateway" });
            return;
        }

        if (IsBlockedDocsPath(context.Request.Path))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var host = context.Request.Headers.Host.ToString();
        var match = _routes.Match(context.Request.Method, context.Request.Path);
        var baseUrl = match is null ? _oldBeBaseUrl : ResolveNewBeBaseUrl(match.Service);
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            await context.Response.WriteAsJsonAsync(new ProblemDetailsLite(
                502,
                "Bad gateway",
                match is null
                    ? "Gateway:OldBeBaseUrl is not configured."
                    : $"Upstream for {match.Service} is not configured."));
            return;
        }

        var target = baseUrl + context.Request.Path + context.Request.QueryString;
        using var request = new HttpRequestMessage(new HttpMethod(context.Request.Method), target);

        // Forward TenantId (header or fallback to hostname-based lookup)
        var tenantId = context.Request.Headers["TenantId"].FirstOrDefault();
        if (string.IsNullOrEmpty(tenantId))
        {
            try
            {
                var resolved = await _tenantLocator.ResolveAsync(host);
                if (resolved.HasValue)
                {
                    tenantId = resolved.Value.ToString();
                    _logger.LogInformation("Resolved tenant {TenantId} from host {Host}", resolved, host);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to resolve tenant for host {Host}", host);
            }
        }

        if (string.IsNullOrEmpty(tenantId))
        {
            tenantId = context.Request.Headers["X-Tenant-Id"].FirstOrDefault();
        }

        if (!string.IsNullOrEmpty(tenantId))
        {
            request.Headers.TryAddWithoutValidation("TenantId", tenantId);
            request.Headers.TryAddWithoutValidation("X-Tenant-Id", tenantId);
        }

        // W3C traceparent is injected by OpenTelemetry HttpClient instrumentation.
        // Keep X-Trace-Id aligned with the current TraceId so logs and Tempo stay joined.
        var traceId = System.Diagnostics.Activity.Current?.TraceId.ToString()
            ?? context.Request.Headers["X-Trace-Id"].FirstOrDefault()
            ?? context.TraceIdentifier
            ?? Guid.NewGuid().ToString("N");
        request.Headers.Remove("X-Trace-Id");
        request.Headers.TryAddWithoutValidation("X-Trace-Id", traceId);

        if (context.Request.ContentLength > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding"))
        {
            request.Content = new StreamContent(context.Request.Body);
            if (!string.IsNullOrEmpty(context.Request.ContentType))
            {
                request.Content.Headers.TryAddWithoutValidation("Content-Type", context.Request.ContentType);
            }
        }

        foreach (var header in context.Request.Headers)
        {
            if (HopByHop.Contains(header.Key))
            {
                continue;
            }

            // Skip TenantId and TraceId (already added above)
            if (string.Equals(header.Key, "TenantId", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(header.Key, "X-Tenant-Id", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(header.Key, "X-Trace-Id", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(header.Key, "Content-Type", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase)) continue;

            if (!request.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray()))
            {
                request.Content?.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
            }
        }

        var client = _httpClientFactory.CreateClient("upstream");
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "Upstream {Target} failed", target);
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            await context.Response.WriteAsJsonAsync(new ProblemDetailsLite(
                502,
                "Bad gateway",
                "The upstream service did not respond."));
            return;
        }

        using (response)
        {
            context.Response.StatusCode = (int)response.StatusCode;
            foreach (var header in response.Headers)
            {
                if (string.Equals(header.Key, "access-control-allow-origin", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(header.Key, "access-control-allow-credentials", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(header.Key, "access-control-allow-headers", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(header.Key, "access-control-allow-methods", StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.Headers[header.Key] = header.Value.ToArray();
                }
                else if (!HopByHop.Contains(header.Key))
                {
                    context.Response.Headers[header.Key] = header.Value.ToArray();
                }
            }

            context.Response.Headers["X-Trace-Id"] = traceId;

            foreach (var header in response.Content.Headers)
            {
                if (!HopByHop.Contains(header.Key))
                {
                    context.Response.Headers[header.Key] = header.Value.ToArray();
                }
            }

            context.Response.Headers.Remove("transfer-encoding");
            await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
        }
    }

    private string? ResolveNewBeBaseUrl(string service) => service switch
    {
        "CA.Identity" => NullIfEmpty(_newBeBaseUrl),
        "CA.PM" => NullIfEmpty(_pmBeBaseUrl),
        "CA.MasterData" => NullIfEmpty(_masterDataBeBaseUrl),
        "CA.CRM" => NullIfEmpty(_crmBeBaseUrl),
        _ => null
    };

    private static string? NullIfEmpty(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    private static bool IsBlockedDocsPath(PathString path)
    {
        var value = path.Value ?? string.Empty;
        return value.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("/openapi", StringComparison.OrdinalIgnoreCase)
            || value.Equals("/openapi.json", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record ProblemDetailsLite(int Status, string Title, string Detail);
}

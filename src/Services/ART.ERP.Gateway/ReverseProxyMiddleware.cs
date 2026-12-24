using System.Net.Http.Headers;

namespace ART.ERP.Gateway;

/// <summary>
/// Forwards the current request to the selected upstream and copies the response back.
/// </summary>
public sealed class ReverseProxyMiddleware
{
    private static readonly HashSet<string> HopByHop = new(StringComparer.OrdinalIgnoreCase)
    {
        "Connection", "Keep-Alive", "Proxy-Authenticate", "Proxy-Authorization",
        "TE", "Trailers", "Transfer-Encoding", "Upgrade", "Host"
    };

    private readonly RequestDelegate _next;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly RouteTable _routes;
    private readonly string _newBeBaseUrl;
    private readonly string _oldBeBaseUrl;
    private readonly ILogger<ReverseProxyMiddleware> _logger;

    public ReverseProxyMiddleware(
        RequestDelegate next,
        IHttpClientFactory httpClientFactory,
        RouteTable routes,
        IConfiguration configuration,
        ILogger<ReverseProxyMiddleware> logger)
    {
        _next = next;
        _httpClientFactory = httpClientFactory;
        _routes = routes;
        _logger = logger;
        _newBeBaseUrl = (configuration["Gateway:NewBeBaseUrl"] ?? string.Empty).TrimEnd('/');
        _oldBeBaseUrl = (configuration["Gateway:OldBeBaseUrl"] ?? string.Empty).TrimEnd('/');
        if (string.IsNullOrWhiteSpace(_newBeBaseUrl))
        {
            throw new InvalidOperationException("Gateway:NewBeBaseUrl is not configured.");
        }
    }

    public async Task InvokeAsync(HttpContext context)
    {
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

        var useNew = _routes.IsNewBe(context.Request.Method, context.Request.Path);
        var baseUrl = useNew ? _newBeBaseUrl : _oldBeBaseUrl;
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            await context.Response.WriteAsJsonAsync(new ProblemDetailsLite(
                502,
                "Bad gateway",
                "Gateway:OldBeBaseUrl is not configured."));
            return;
        }

        var target = baseUrl + context.Request.Path + context.Request.QueryString;
        using var request = new HttpRequestMessage(new HttpMethod(context.Request.Method), target);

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
                if (!HopByHop.Contains(header.Key))
                {
                    context.Response.Headers[header.Key] = header.Value.ToArray();
                }
            }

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

    private static bool IsBlockedDocsPath(PathString path)
    {
        var value = path.Value ?? string.Empty;
        return value.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("/openapi", StringComparison.OrdinalIgnoreCase)
            || value.Equals("/openapi.json", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record ProblemDetailsLite(int Status, string Title, string Detail);
}

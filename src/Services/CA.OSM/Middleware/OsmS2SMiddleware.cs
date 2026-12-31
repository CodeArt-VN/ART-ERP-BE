using System.Security.Cryptography;
using System.Text;
using CA.DAL;
using CA.OSM.Infrastructure;
using Microsoft.Extensions.Options;

namespace CA.OSM.Middleware;

/// <summary>Validates HMAC signatures on S2S routes. User JWT is not accepted on these paths.</summary>
public static class OsmS2SMiddleware
{
    /// <summary>HttpContext item set after a valid S2S signature.</summary>
    public const string AuthenticatedItem = "OsmS2S";

    private static readonly PathString Subscribers = "/api/v1/OSM/Subscription/Subscribers";
    private static readonly PathString Devices = "/api/v1/OSM/Subscription/DeviceEndpoints";
    private static readonly PathString Preferences = "/api/v1/OSM/Subscription/Preferences/";
    private static readonly PathString Internal = "/api/v1/OSM/Internal";

    /// <summary>Adds the S2S HMAC middleware. Place it after <c>UseCaTenantContext</c>.</summary>
    /// <param name="app">Application builder.</param>
    /// <returns>The same builder.</returns>
    public static IApplicationBuilder UseOsmS2S(this IApplicationBuilder app)
        => app.Use(async (context, next) =>
        {
            if (!IsS2S(context.Request))
            {
                await next(context);
                return;
            }

            var options = context.RequestServices.GetRequiredService<IOptions<S2SOptions>>().Value;
            if (!TryValidate(context, options, out var error))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { status = 401, title = "Unauthorized", detail = error });
                return;
            }

            context.Items[AuthenticatedItem] = true;
            await next(context);
        });

    private static bool IsS2S(HttpRequest request)
    {
        if (request.Path.StartsWithSegments(Internal, StringComparison.OrdinalIgnoreCase)) return true;
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)) return false;
        if (request.Path.StartsWithSegments(Subscribers, StringComparison.OrdinalIgnoreCase)) return true;
        if (request.Path.StartsWithSegments(Devices, StringComparison.OrdinalIgnoreCase)) return true;
        return request.Path.StartsWithSegments(Preferences, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryValidate(HttpContext context, S2SOptions options, out string error)
    {
        error = "Invalid S2S signature.";
        if (string.IsNullOrWhiteSpace(options.HmacSecret)) return false;

        var serviceId = context.Request.Headers["X-Service-Id"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(serviceId)
            || !options.AllowedServiceIds.Contains(serviceId, StringComparer.OrdinalIgnoreCase))
            return false;

        var timestampText = context.Request.Headers["X-Timestamp"].FirstOrDefault();
        var signature = context.Request.Headers["X-HMAC-Signature"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(timestampText) || string.IsNullOrWhiteSpace(signature)) return false;
        if (!long.TryParse(timestampText, out var timestamp)) return false;

        var skew = Math.Max(30, options.ClockSkewSeconds);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (Math.Abs(now - timestamp) > skew) return false;

        var tenant = context.Request.Headers[RequestTenantContext.HeaderName].FirstOrDefault() ?? string.Empty;
        var pathAndQuery = context.Request.Path + context.Request.QueryString;
        var payload = timestampText + "\n" + context.Request.Method + "\n" + pathAndQuery + "\n" + tenant;
        var expected = Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(options.HmacSecret),
            Encoding.UTF8.GetBytes(payload)));

        var left = Encoding.UTF8.GetBytes(expected);
        var right = Encoding.UTF8.GetBytes(signature.Trim().ToLowerInvariant());
        if (left.Length != right.Length || !CryptographicOperations.FixedTimeEquals(left, right)) return false;

        error = string.Empty;
        return true;
    }
}

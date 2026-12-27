using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace CA.DAL;

/// <summary>
/// Requires a Gateway/JWT-verified tenant header. Missing → 401, JWT mismatch → 403.
/// </summary>
public sealed class TenantContextMiddleware
{
    private readonly RequestDelegate _next;

    public TenantContextMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/health"))
        {
            await _next(context);
            return;
        }

        var header = context.Request.Headers[RequestTenantContext.HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(header))
        {
            header = context.Request.Headers[RequestTenantContext.LegacyHeaderName].FirstOrDefault();
        }

        if (string.IsNullOrWhiteSpace(header))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new
            {
                status = 401,
                title = "Unauthorized",
                detail = "X-Tenant-Id is required."
            });
            return;
        }

        header = header.Trim();
        var claim = context.User.FindFirst("tenant_id")?.Value
            ?? context.User.FindFirst("TenantId")?.Value
            ?? context.User.FindFirst("tid")?.Value;
        if (!string.IsNullOrWhiteSpace(claim)
            && !string.Equals(claim.Trim(), header, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                status = 403,
                title = "Forbidden",
                detail = "X-Tenant-Id does not match the authenticated tenant."
            });
            return;
        }

        context.Request.Headers[RequestTenantContext.HeaderName] = header;
        context.Request.Headers[RequestTenantContext.LegacyHeaderName] = header;
        context.Items[RequestTenantContext.LegacyHeaderName] = header;
        await _next(context);
    }
}

public static class TenantContextMiddlewareExtensions
{
    public static IApplicationBuilder UseCaTenantContext(this IApplicationBuilder app)
        => app.UseMiddleware<TenantContextMiddleware>();
}

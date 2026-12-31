using CA.DAL;
using CA.OSM.Infrastructure.Workers;
using Microsoft.Extensions.Options;

using CA.OSM.Infrastructure;

namespace CA.OSM.Middleware;

/// <summary>Registers request tenants with the workers and guards writes to configuration CRUD routes.</summary>
public static class OsmMiddleware
{
    private static readonly string[] ConfigRoutes = ["/api/v1/OSM/Category", "/api/v1/OSM/Channel", "/api/v1/OSM/Template"];

    /// <summary>Adds the CA.OSM request middleware. Place it after <c>UseCaTenantContext</c>.</summary>
    /// <param name="app">Application builder.</param>
    /// <returns>The same builder.</returns>
    public static IApplicationBuilder UseOsmMiddleware(this IApplicationBuilder app)
        => app.Use(async (context, next) =>
        {
            var tenant = context.Request.Headers[RequestTenantContext.HeaderName].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(tenant)
                && (context.Items.ContainsKey(OsmS2SMiddleware.AuthenticatedItem) || context.User.Identity?.IsAuthenticated == true))
            {
                context.RequestServices.GetRequiredService<TenantRegistry>().Observe(tenant);
            }

            if (context.User.Identity?.IsAuthenticated == true)
            {

                if (IsConfigWrite(context.Request))
                {
                    var options = context.RequestServices.GetRequiredService<IOptions<OsmOptions>>().Value;
                    if (!OsmAccess.IsAdmin(context.User, options))
                    {
                        await Results.Problem(
                            statusCode: StatusCodes.Status403Forbidden,
                            title: "Forbidden",
                            detail: "Notification administration rights are required.").ExecuteAsync(context);
                        return;
                    }
                }
            }

            await next(context);
        });

    private static bool IsConfigWrite(HttpRequest request)
    {
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method)) return false;
        foreach (var route in ConfigRoutes)
        {
            if (!request.Path.StartsWithSegments(route, StringComparison.OrdinalIgnoreCase, out var rest)) continue;
            var tail = rest.Value?.Trim('/') ?? string.Empty;
            return !(HttpMethods.IsPost(request.Method)
                && (tail.Equals("query", StringComparison.OrdinalIgnoreCase) || tail.Equals("aggregate", StringComparison.OrdinalIgnoreCase)));
        }

        return false;
    }
}

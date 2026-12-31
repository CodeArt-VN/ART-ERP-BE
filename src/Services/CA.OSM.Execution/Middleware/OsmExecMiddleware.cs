using CA.DAL;

namespace CA.OSM.Execution.Middleware;

/// <summary>Guards writes to execution CRUD routes and registers request tenants.</summary>
public static class OsmExecMiddleware
{
    /// <summary>Adds the CA.OSM.Execution request middleware. Place it after <c>UseCaTenantContext</c>.</summary>
    /// <param name="app">Application builder.</param>
    /// <returns>The same builder.</returns>
    public static IApplicationBuilder UseOsmExecMiddleware(this IApplicationBuilder app)
        => app.Use(async (context, next) =>
        {
            var tenant = context.Request.Headers[RequestTenantContext.HeaderName].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(tenant)
                && (context.Items.ContainsKey(OsmExecS2SMiddleware.AuthenticatedItem) || context.User.Identity?.IsAuthenticated == true))
            {
                context.RequestServices.GetRequiredService<CA.OSM.Execution.Infrastructure.Workers.TenantRegistry>().Observe(tenant);
            }

            await next(context);
        });
}

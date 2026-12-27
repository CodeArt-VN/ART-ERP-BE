using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry.Trace;

namespace CA.DAL;

/// <summary>Registers <c>CA.DAL</c> services.</summary>
public static class DalServiceCollectionExtensions
{
    /// <summary>
    /// Registers tenant context, connection resolver, SQL Server factory, query cache, and Dapper data access.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configure">Optional overrides applied after binding the <c>Dal</c> section.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddCaDal(this IServiceCollection services, Action<DalOptions>? configure = null)
    {
        services.AddHttpContextAccessor();
        services.AddMemoryCache();
        services.AddOptions<DalOptions>().BindConfiguration("Dal");
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSource(DalTelemetry.SourceName));
        services.AddScoped<ITenantContext, RequestTenantContext>();
        services.AddSingleton<ITenantConnectionResolver, SqlTenantConnectionResolver>();
        services.AddSingleton<TenantQueryCache>();
        services.AddScoped<IDbConnectionFactory, SqlDbConnectionFactory>();
        services.AddScoped<IDataAccess>(sp => new DapperDataAccess(
            sp.GetRequiredService<IDbConnectionFactory>(),
            sp.GetRequiredService<ITenantContext>(),
            sp.GetRequiredService<TenantQueryCache>(),
            sp.GetRequiredService<IOptions<DalOptions>>(),
            sp.GetRequiredService<ILogger<DapperDataAccess>>()));
        return services;
    }
}

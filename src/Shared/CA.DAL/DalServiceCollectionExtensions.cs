using Microsoft.Extensions.DependencyInjection;

namespace CA.DAL;

public static class DalServiceCollectionExtensions
{
    /// <summary>
    /// Registers tenant context, connection resolver, SQL Server factory, and Dapper data access.
    /// </summary>
    public static IServiceCollection AddCaDal(this IServiceCollection services, Action<DalOptions>? configure = null)
    {
        services.AddHttpContextAccessor();
        services.AddMemoryCache();
        services.AddOptions<DalOptions>().BindConfiguration("Dal");
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.AddScoped<ITenantContext, RequestTenantContext>();
        services.AddSingleton<ITenantConnectionResolver, SqlTenantConnectionResolver>();
        services.AddScoped<IDbConnectionFactory, SqlDbConnectionFactory>();
        services.AddScoped<IDataAccess, DapperDataAccess>();
        return services;
    }
}

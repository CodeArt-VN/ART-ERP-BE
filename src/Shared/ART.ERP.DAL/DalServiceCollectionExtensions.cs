using Microsoft.Extensions.DependencyInjection;

namespace ART.ERP.DAL;

public static class DalServiceCollectionExtensions
{
    /// <summary>
    /// Registers tenant context, connection factory, and Dapper data access.
    /// </summary>
    public static IServiceCollection AddCodeArtData(this IServiceCollection services)
    {
        services.AddScoped<ITenantContext, ConfigurationTenantContext>();
        services.AddScoped<IDbConnectionFactory, SqlDbConnectionFactory>();
        services.AddScoped<IDataAccess, DapperDataAccess>();
        return services;
    }

    /// <summary>Compatibility alias used by the API host.</summary>
    public static IServiceCollection AddArtErpDal(this IServiceCollection services) =>
        services.AddCodeArtData();
}

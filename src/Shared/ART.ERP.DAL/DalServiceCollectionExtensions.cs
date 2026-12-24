using Microsoft.Extensions.DependencyInjection;

namespace ART.ERP.DAL;

public static class DalServiceCollectionExtensions
{
    public static IServiceCollection AddArtErpDal(this IServiceCollection services)
    {
        services.AddScoped<IDataAccess, SqlDataAccess>();
        return services;
    }
}

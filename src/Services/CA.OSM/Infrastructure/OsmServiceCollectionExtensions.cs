using CA.OSM.Infrastructure.Workers;
using Microsoft.Extensions.Options;

namespace CA.OSM.Infrastructure;

/// <summary>Registers CA.OSM services.</summary>
public static class OsmServiceCollectionExtensions
{
    /// <summary>Registers options, tenant database access and campaign authorization.</summary>
    /// <param name="services">Service collection after <c>AddCaDal</c>.</param>
    /// <param name="configuration">Configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddOsm(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OsmOptions>().Bind(configuration.GetSection("Osm"));
        services.AddOptions<S2SOptions>()
            .Bind(configuration.GetSection("S2S"))
            .PostConfigure(options => BindAllowedServiceIds(configuration, options));
        UseDb.Register(services);
        services.AddSingleton<TenantRegistry>();
        services.AddSingleton<CatalogTenants>();
        services.AddHttpClient(OsmExecutionClient.ClientName, (sp, client) =>
            {
                var options = sp.GetRequiredService<IOptions<OsmOptions>>().Value;
                if (!string.IsNullOrWhiteSpace(options.ExecutionHttpBase))
                    client.BaseAddress = new Uri(options.ExecutionHttpBase);
                client.Timeout = TimeSpan.FromSeconds(15);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                EnableMultipleHttp2Connections = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                AllowAutoRedirect = false
            })
            .RemoveAllLoggers();
        services.AddSingleton<OsmExecutionClient>();
        var redisCs = configuration["Osm:RedisConnection"];
        if (!string.IsNullOrWhiteSpace(redisCs))
            services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ => StackExchange.Redis.ConnectionMultiplexer.Connect(redisCs));
        services.AddSingleton<ICampaignControlPublisher>(sp =>
            new CampaignControlPublisher(sp.GetService<StackExchange.Redis.IConnectionMultiplexer>()));
        services.AddHostedService<OutboxPublisherWorker>();
        services.AddHostedService<UserSyncBackfillWorker>();

        services.AddAuthorizationBuilder()
            .AddPolicy(OsmAccess.AdminPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => context.Resource is HttpContext http
                    && OsmAccess.IsAdmin(context.User, http.RequestServices.GetRequiredService<IOptions<OsmOptions>>().Value)))
            .AddPolicy(OsmAccess.ControlPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => context.Resource is HttpContext http
                    && OsmAccess.IsControlAllowed(context.User, http.RequestServices.GetRequiredService<IOptions<OsmOptions>>().Value)));
        return services;
    }

    /// <summary>Binds <c>S2S:AllowedServiceIds</c> from an array or a comma-separated environment value.</summary>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="options">S2S options being configured.</param>
    private static void BindAllowedServiceIds(IConfiguration configuration, S2SOptions options)
    {
        var section = configuration.GetSection("S2S:AllowedServiceIds");
        var raw = section.Value;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            options.AllowedServiceIds = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return;
        }

        var children = section.GetChildren()
            .Select(child => child.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .ToArray();
        if (children.Length > 0)
            options.AllowedServiceIds = children;
    }
}

using CA.DAL;
using CA.OSM.Execution.Infrastructure.Providers;
using CA.OSM.Execution.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CA.OSM.Execution.Infrastructure;

/// <summary>Registers CA.OSM.Execution services.</summary>
public static class OsmExecServiceCollectionExtensions
{
    /// <summary>Registers options, database, providers and workers.</summary>
    /// <param name="services">Service collection after <c>AddCaDal</c>.</param>
    /// <param name="configuration">Configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddOsmExec(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OsmExecOptions>().Bind(configuration.GetSection("OsmExecution"));
        services.AddOptions<S2SOptions>()
            .Bind(configuration.GetSection("S2S"))
            .PostConfigure(options => BindAllowedServiceIds(configuration, options));
        services.AddSingleton<IOsmExecConnectionProvider, OsmExecConnectionProvider>();
        services.Replace(ServiceDescriptor.Singleton<ITenantConnectionResolver, OsmExecConnectionResolver>());
        OsmExecDb.Register(services);
        services.AddSingleton<TenantRegistry>();
        services.AddSingleton<CatalogTenants>();

        services.AddHttpClient(ProviderHttp.ClientName, client => client.Timeout = TimeSpan.FromSeconds(15))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                EnableMultipleHttp2Connections = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                AllowAutoRedirect = false
            })
            .RemoveAllLoggers();

        services.AddHttpClient(OsmConfigClient.ClientName, client =>
            {
                var settings = configuration.GetSection("OsmExecution:ConfigService").Get<ConfigServiceOptions>() ?? new ConfigServiceOptions();
                if (!string.IsNullOrWhiteSpace(settings.HttpBase))
                    client.BaseAddress = new Uri(settings.HttpBase);
                client.Timeout = TimeSpan.FromSeconds(15);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                EnableMultipleHttp2Connections = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                AllowAutoRedirect = false
            })
            .RemoveAllLoggers();

        services.AddSingleton<IOsmConfigClient, OsmConfigClient>();
        var redisCs = configuration.GetSection("OsmExecution:Workers")["RedisConnection"]
            ?? configuration["OsmExecution:RedisConnection"];
        if (!string.IsNullOrWhiteSpace(redisCs))
            services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ => StackExchange.Redis.ConnectionMultiplexer.Connect(redisCs));
        services.AddSingleton(sp => new CA.OSM.Execution.Infrastructure.Helpers.DistributedRateLimiter(
            sp.GetRequiredService<OsmExecDb>(),
            sp.GetService<StackExchange.Redis.IConnectionMultiplexer>(),
            sp.GetRequiredService<IOptions<OsmExecOptions>>()));

        if (configuration.GetValue("OsmExecution:Providers:Simulate", false))
        {
            foreach (var channel in new[] { Channels.Push, Channels.Email, Channels.Sms, Channels.Webhook })
            {
                services.AddSingleton<INotificationProvider>(new SimulatedNotificationProvider(channel));
            }
        }
        else
        {
            services.AddSingleton<INotificationProvider, PushNotificationProvider>();
            services.AddSingleton<INotificationProvider, EmailNotificationProvider>();
            services.AddSingleton<INotificationProvider, SmsNotificationProvider>();
            services.AddSingleton<INotificationProvider, WebhookNotificationProvider>();
        }

        AddWorker<OsmExecPlannerWorker>(services);
        AddWorker<OsmExecDispatcherWorker>(services);
        AddWorker<OsmExecCheckpointWorker>(services);
        AddWorker<OsmExecRetentionWorker>(services);
        AddWorker<OsmExecAutoDiscoveryWorker>(services);

        services.AddAuthorizationBuilder().AddPolicy(OsmExecAccess.AdminPolicy, policy => policy
            .RequireAuthenticatedUser()
            .RequireAssertion(context => context.Resource is HttpContext http
                && OsmExecAccess.IsAdmin(context.User, http.RequestServices.GetRequiredService<IOptions<OsmExecOptions>>().Value)));
        return services;
    }

    private static void AddWorker<T>(IServiceCollection services) where T : BackgroundService
    {
        services.AddSingleton<T>();
        services.AddHostedService(sp => sp.GetRequiredService<T>());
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

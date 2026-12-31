using System.Collections.Concurrent;
using CA.DAL;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CA.OSM.Infrastructure.Workers;

/// <summary>Tenants served by the background workers.</summary>
public sealed class TenantRegistry
{
    private const int MaxObserved = 10_000;
    private readonly ConcurrentDictionary<string, byte> _tenants = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the registry from <c>Osm:Workers:Tenants</c>.</summary>
    /// <param name="options">Service options.</param>
    public TenantRegistry(IOptions<OsmOptions> options)
    {
        foreach (var tenant in options.Value.Workers.Tenants)
        {
            if (!string.IsNullOrWhiteSpace(tenant)) _tenants.TryAdd(tenant.Trim(), 0);
        }
    }

    /// <summary>Adds a tenant seen on an authenticated request.</summary>
    /// <param name="tenantId">Tenant key.</param>
    public void Observe(string tenantId)
    {
        if (_tenants.Count < MaxObserved) _tenants.TryAdd(tenantId, 0);
    }

    /// <summary>Returns all observed tenant ids.</summary>
    public IReadOnlyCollection<string> All() => _tenants.Keys.ToArray();
}

/// <summary>Abstract base class for tenant-scoped background workers.</summary>
public abstract class TenantWorker : BackgroundService
{
    private readonly TenantRegistry _registry;
    private readonly OsmOptions _options;
    private readonly ILogger _logger;

    /// <summary>Creates the worker with required dependencies.</summary>
    protected TenantWorker(UseDb db, TenantRegistry tenants, IOptions<OsmOptions> options, ILogger logger) : base()
    {
        Db = db;
        _registry = tenants;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>Database access.</summary>
    protected UseDb Db { get; }

    /// <summary>Tenant registry.</summary>
    protected TenantRegistry Tenants => _registry;

    /// <summary>Service options.</summary>
    protected OsmOptions Options => _options;

    /// <summary>Logger.</summary>
    protected ILogger Logger => _logger;

    /// <summary>Delay between idle polls.</summary>
    protected virtual TimeSpan IdleDelay => TimeSpan.FromSeconds(1);

    /// <summary>Adds a tenant seen on an authenticated request.</summary>
    protected void Observe(string tenantId) => _registry.Observe(tenantId);

    /// <summary>Runs the worker loop for each tenant.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var tenant in _registry.All())
            {
                if (stoppingToken.IsCancellationRequested) break;
                try
                {
                    var didWork = await RunOnceAsync(tenant, stoppingToken);
                    if (!didWork) await Task.Delay(IdleDelay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    // Ignore and continue; the next iteration will try again.
                }
            }
        }
    }

    /// <summary>Runs one full pass for a tenant.</summary>
    protected abstract Task<bool> RunOnceAsync(string tenantId, CancellationToken cancellationToken);

    /// <summary>Runs one pass. Used by integration tests.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when work was done.</returns>
    public Task<bool> PumpOnceAsync(string tenantId, CancellationToken cancellationToken)
        => RunOnceAsync(tenantId, cancellationToken);

    /// <summary>Stops the worker gracefully.</summary>
    public override Task StopAsync(CancellationToken cancellationToken) => base.StopAsync(cancellationToken);
}

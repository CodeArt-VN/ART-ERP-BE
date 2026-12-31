using System.Collections.Concurrent;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CA.OSM.Execution.Infrastructure.Workers;

/// <summary>Tenants served by the background workers, seeded from config.</summary>
public sealed class TenantRegistry
{
    private const int MaxObserved = 10_000;
    private readonly ConcurrentDictionary<string, byte> _tenants = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the registry from <c>OsmExecution:Workers:Tenants</c>.</summary>
    /// <param name="options">Service options.</param>
    public TenantRegistry(IOptions<OsmExecOptions> options)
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

/// <summary>Abstract base class for tenant-scoped Execution Plane workers.</summary>
public abstract class OsmExecWorkerBase : BackgroundService
{
    private readonly TenantRegistry _registry;
    private readonly OsmExecOptions _options;
    private readonly ILogger _logger;

    /// <summary>Creates the worker with required dependencies.</summary>
    /// <param name="db">Execution database factory.</param>
    /// <param name="tenants">Tenant registry.</param>
    /// <param name="options">Service options.</param>
    /// <param name="logger">Logger.</param>
    protected OsmExecWorkerBase(OsmExecDb db, TenantRegistry tenants, IOptions<OsmExecOptions> options, ILogger logger)
    {
        Db = db;
        _registry = tenants;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>Execution database access.</summary>
    protected OsmExecDb Db { get; }

    /// <summary>Tenant registry.</summary>
    protected TenantRegistry Tenants => _registry;

    /// <summary>Service options.</summary>
    protected OsmExecOptions Options => _options;

    /// <summary>Worker settings.</summary>
    protected WorkerOptions Worker => _options.Workers;

    /// <summary>Logger.</summary>
    protected ILogger Logger => _logger;

    /// <summary>Delay between idle polls.</summary>
    protected virtual TimeSpan IdleDelay => TimeSpan.FromMilliseconds(Math.Max(200, _options.Workers.PollIntervalMs));

    /// <summary>Adds a tenant seen on discovery or an ingest call.</summary>
    /// <param name="tenantId">Tenant key.</param>
    protected void Observe(string tenantId) => _registry.Observe(tenantId);

    /// <summary>Runs the worker loop for each tenant.</summary>
    /// <param name="stoppingToken">Host shutdown token.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Workers.Enabled)
        {
            _logger.LogInformation("{Worker} is disabled.", GetType().Name);
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var tenants = _registry.All();
            if (tenants.Count == 0)
            {
                await Task.Delay(IdleDelay, stoppingToken);
                continue;
            }

            var anyWork = false;
            foreach (var tenant in tenants)
            {
                if (stoppingToken.IsCancellationRequested) break;
                try
                {
                    anyWork |= await RunOnceAsync(tenant, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "{Worker} failed for tenant {TenantId}", GetType().Name, tenant);
                }
            }

            if (!anyWork) await Task.Delay(IdleDelay, stoppingToken);
        }
    }

    /// <summary>Runs one full pass for a tenant.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when work was done.</returns>
    protected abstract Task<bool> RunOnceAsync(string tenantId, CancellationToken cancellationToken);
}

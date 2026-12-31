using CA.DAL;
using Microsoft.Extensions.Options;

namespace CA.OSM.Execution.Infrastructure.Workers;

/// <summary>
/// Discovers active catalog tenants and returns expired batch leases to the pending pool.
/// </summary>
public sealed class OsmExecAutoDiscoveryWorker : OsmExecWorkerBase
{
    private readonly TenantRegistry _registry;
    private readonly CatalogTenants _catalog;

    /// <summary>Creates the worker.</summary>
    /// <param name="db">Execution data access factory.</param>
    /// <param name="tenants">Tenant registry.</param>
    /// <param name="catalog">Catalog tenant reader.</param>
    /// <param name="options">Service options.</param>
    /// <param name="logger">Logger.</param>
    public OsmExecAutoDiscoveryWorker(
        OsmExecDb db,
        TenantRegistry tenants,
        CatalogTenants catalog,
        IOptions<OsmExecOptions> options,
        ILogger<OsmExecAutoDiscoveryWorker> logger)
        : base(db, tenants, options, logger)
    {
        _registry = tenants;
        _catalog = catalog;
    }

    /// <inheritdoc />
    protected override TimeSpan IdleDelay => TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Worker.Enabled)
        {
            Logger.LogInformation("{Worker} is disabled.", GetType().Name);
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DiscoverAsync(stoppingToken);
                foreach (var tenant in _registry.All())
                {
                    if (stoppingToken.IsCancellationRequested) break;
                    await RunOnceAsync(tenant, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Auto-discovery pass failed");
            }

            await Task.Delay(IdleDelay, stoppingToken);
        }
    }

    /// <inheritdoc />
    protected override async Task<bool> RunOnceAsync(string tenantId, CancellationToken ct)
    {
        await using var scope = Db.Open(tenantId);
        var recovered = await scope.Db.ExecuteAsync(
            """
            UPDATE dbo.tbl_OSM_ExecBatch
            SET Status = 'Pending', LeaseOwner = NULL, LeaseUntil = NULL, UpdatedAt = SYSUTCDATETIME()
            WHERE TenantId = @TenantId
              AND Status = 'Claimed'
              AND LeaseUntil IS NOT NULL
              AND LeaseUntil < SYSUTCDATETIME()
            """,
            new { TenantId = tenantId },
            ct);

        if (recovered > 0)
            Logger.LogInformation("Recovered {Count} expired batch leases for tenant {TenantId}", recovered, tenantId);

        return recovered > 0;
    }

    private async Task DiscoverAsync(CancellationToken ct)
    {
        try
        {
            foreach (var tenant in await _catalog.ListActiveAsync(ct))
                _registry.Observe(tenant);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Catalog tenant discovery failed");
        }

        try
        {
            await using var scope = Db.Open(_registry.All().FirstOrDefault() ?? "1");
            var discovered = await scope.Db.QueryAsync<string>(
                """
                SELECT DISTINCT TenantId FROM dbo.tbl_OSM_ExecCampaign
                UNION
                SELECT DISTINCT TenantId FROM dbo.tbl_OSM_ExecBatch
                """,
                cancellationToken: ct,
                role: DbRole.ReadOnly);
            foreach (var id in discovered)
            {
                if (!string.IsNullOrWhiteSpace(id)) _registry.Observe(id);
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Execution tenant discovery failed");
        }
    }
}

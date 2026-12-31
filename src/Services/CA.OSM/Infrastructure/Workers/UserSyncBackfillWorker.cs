using CA.DAL;
using Microsoft.Extensions.Options;

namespace CA.OSM.Infrastructure.Workers;

/// <summary>Copies leftover legacy subscription rows into <c>tbl_OSM_Subscriber</c> once per tenant.</summary>
public sealed class UserSyncBackfillWorker : BackgroundService
{
    private readonly CatalogTenants _catalog;
    private readonly UseDb _db;
    private readonly TenantRegistry _tenants;
    private readonly OsmOptions _options;
    private readonly ILogger<UserSyncBackfillWorker> _logger;
    private readonly HashSet<string> _done = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the worker.</summary>
    /// <param name="catalog">Catalog tenant reader.</param>
    /// <param name="db">Tenant data access factory.</param>
    /// <param name="tenants">Tenant registry.</param>
    /// <param name="options">Service options.</param>
    /// <param name="logger">Logger.</param>
    public UserSyncBackfillWorker(
        CatalogTenants catalog,
        UseDb db,
        TenantRegistry tenants,
        IOptions<OsmOptions> options,
        ILogger<UserSyncBackfillWorker> logger)
    {
        _catalog = catalog;
        _db = db;
        _tenants = tenants;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Workers.Enabled) return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var tenant in await SafeCatalogAsync(stoppingToken))
                    _tenants.Observe(tenant);

                foreach (var tenant in _tenants.All())
                {
                    if (_done.Contains(tenant)) continue;
                    try
                    {
                        await BackfillAsync(tenant, stoppingToken);
                        _done.Add(tenant);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "User sync backfill failed for tenant {TenantId}", tenant);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "User sync backfill pass failed");
            }

            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }

    private async Task<IReadOnlyList<string>> SafeCatalogAsync(CancellationToken ct)
    {
        try { return await _catalog.ListActiveAsync(ct); }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Catalog tenant discovery failed");
            return [];
        }
    }

    private async Task BackfillAsync(string tenantId, CancellationToken ct)
    {
        await using var scope = _db.Open(tenantId);
        var db = scope.Db;
        var copied = 0;
        copied += await CopyIfPresentAsync(db, "dbo.tbl_OSM_UserSubscription", "IDUser", ct);
        copied += await CopyIfPresentAsync(db, "dbo.tbl_OSM_UserSubcription", "IDUser", ct);
        if (copied > 0)
            _logger.LogInformation("Backfilled {Count} subscribers for tenant {TenantId}", copied, tenantId);
    }

    private static async Task<int> CopyIfPresentAsync(IDataAccess db, string table, string userColumn, CancellationToken ct)
    {
        var exists = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID(@Table, 'U') IS NULL THEN 0 ELSE 1 END",
            new { Table = table }, ct);
        if (exists == 0) return 0;

        return await db.ExecuteAsync(
            $"""
            INSERT INTO dbo.tbl_OSM_Subscriber (UserKey, Email, Phone, PreferredLang, IsDisabled, IsDeleted)
            SELECT LEFT(s.{userColumn}, 128), LEFT(s.Email, 256), LEFT(s.Phone, 32), 'vi', s.IsDisabled, s.IsDeleted
            FROM {table} s
            WHERE s.{userColumn} IS NOT NULL
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.tbl_OSM_Subscriber t
                  WHERE t.UserKey = LEFT(s.{userColumn}, 128) AND t.IsDeleted = 0)
            """,
            cancellationToken: ct);
    }
}

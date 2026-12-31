using Microsoft.Extensions.Options;

namespace CA.OSM.Execution.Infrastructure.Workers;

/// <summary>Purges delivery rows older than <c>DeliveryRetentionDays</c>.</summary>
public sealed class OsmExecRetentionWorker : OsmExecWorkerBase
{
    /// <summary>Creates the worker.</summary>
    /// <param name="db">Tenant data access factory.</param>
    /// <param name="tenants">Tenant registry.</param>
    /// <param name="options">Service options.</param>
    /// <param name="logger">Logger.</param>
    public OsmExecRetentionWorker(
        OsmExecDb db,
        TenantRegistry tenants,
        IOptions<OsmExecOptions> options,
        ILogger<OsmExecRetentionWorker> logger)
        : base(db, tenants, options, logger)
    {
    }

    /// <inheritdoc />
    protected override TimeSpan IdleDelay => TimeSpan.FromHours(6);

    /// <inheritdoc />
    protected override async Task<bool> RunOnceAsync(string tenantId, CancellationToken ct)
    {
        await using var scope = Db.Open(tenantId);
        var days = Math.Max(1, Options.DeliveryRetentionDays);
        var deleted = await scope.Db.ExecuteAsync(
            """
            DELETE TOP (5000) FROM dbo.tbl_OSM_ExecDelivery
            WHERE TenantId = @TenantId AND CreatedAt < DATEADD(DAY, -@Days, SYSUTCDATETIME())
            """,
            new { TenantId = tenantId, Days = days },
            ct,
            commandTimeout: 120);

        if (deleted > 0)
            Logger.LogInformation("Purged {Count} delivery rows for tenant {TenantId}", deleted, tenantId);
        return deleted >= 5000;
    }
}

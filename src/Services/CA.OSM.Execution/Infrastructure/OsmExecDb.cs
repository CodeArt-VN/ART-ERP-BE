using CA.DAL;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CA.OSM.Execution.Infrastructure;

/// <summary>
/// Opens a tenant-bound <see cref="IDataAccess"/> scope against the shared Execution DB
/// (<c>ConnectionStrings:OsmExecution</c>). Multi-tenant: <see cref="Open"/> sets the ambient
/// tenant id so Execution SQL can filter rows. The connection itself is always OsmExecution.
/// </summary>
public sealed class OsmExecDb
{
    private static readonly AsyncLocal<string?> AmbientTenant = new();
    private readonly IServiceScopeFactory _scopes;

    /// <summary>Creates the factory.</summary>
    /// <param name="scopes">Scope factory.</param>
    public OsmExecDb(IServiceScopeFactory scopes) => _scopes = scopes;

    /// <summary>Registers <see cref="OsmExecDb"/> and lets background scopes choose their tenant.</summary>
    /// <param name="services">Service collection after <c>AddCaDal</c>.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection Register(IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Scoped<ITenantContext>(sp => AmbientTenant.Value is { } tenant
            ? new WorkerTenantContext(tenant)
            : ActivatorUtilities.CreateInstance<RequestTenantContext>(sp)));
        services.AddSingleton<OsmExecDb>();
        return services;
    }

    /// <summary>Opens a new data access scope for <paramref name="tenantId"/>.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <returns>A scope the caller must dispose.</returns>
    public DbScope Open(string tenantId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        var scope = _scopes.CreateAsyncScope();
        var previous = AmbientTenant.Value;
        AmbientTenant.Value = tenantId;
        try
        {
            return new DbScope(scope, scope.ServiceProvider.GetRequiredService<IDataAccess>());
        }
        catch
        {
            scope.Dispose();
            throw;
        }
        finally
        {
            AmbientTenant.Value = previous;
        }
    }

    /// <summary>Runs <paramref name="work"/> in one transaction and commits it. An exception rolls back.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="db">Data access.</param>
    /// <param name="work">Work to run.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The result of <paramref name="work"/>.</returns>
    public static async Task<T> InTransactionAsync<T>(IDataAccess db, Func<Task<T>> work, CancellationToken ct)
    {
        await using var tx = await db.BeginTransactionAsync(ct);
        var result = await work();
        await tx.CommitAsync(ct);
        return result;
    }

    private sealed class WorkerTenantContext(string tenantId) : ITenantContext
    {
        public string TenantId { get; } = tenantId;
        public DbRole DbRole { get; set; } = DbRole.Primary;
    }
}

/// <summary>A tenant-bound data access scope for the Execution DB.</summary>
public sealed class DbScope : IAsyncDisposable
{
    private readonly AsyncServiceScope _scope;

    internal DbScope(AsyncServiceScope scope, IDataAccess db)
    {
        _scope = scope;
        Db = db;
    }

    /// <summary>Data access of the scope.</summary>
    public IDataAccess Db { get; }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _scope.DisposeAsync();
}

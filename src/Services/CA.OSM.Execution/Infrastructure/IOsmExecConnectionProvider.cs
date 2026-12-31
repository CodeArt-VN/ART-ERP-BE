using Microsoft.Data.SqlClient;

namespace CA.OSM.Execution.Infrastructure;

/// <summary>Provides the shared Execution database connection string.</summary>
public interface IOsmExecConnectionProvider
{
    /// <summary>Returns <c>ConnectionStrings:OsmExecution</c>.</summary>
    /// <returns>The Execution connection string.</returns>
    string GetConnectionString();
}

/// <summary>Reads <c>ConnectionStrings:OsmExecution</c> once at startup.</summary>
public sealed class OsmExecConnectionProvider : IOsmExecConnectionProvider
{
    private readonly string _connectionString;

    /// <summary>Creates the provider.</summary>
    /// <param name="configuration">Application configuration.</param>
    public OsmExecConnectionProvider(IConfiguration configuration)
    {
        var cs = configuration.GetConnectionString("OsmExecution");
        if (string.IsNullOrWhiteSpace(cs))
            throw new InvalidOperationException("ConnectionStrings:OsmExecution is not configured.");
        _connectionString = cs;
    }

    /// <inheritdoc />
    public string GetConnectionString() => _connectionString;
}

/// <summary>Routes every tenant id to the shared Execution database while still requiring a tenant key.</summary>
public sealed class OsmExecConnectionResolver : CA.DAL.ITenantConnectionResolver
{
    private readonly IOsmExecConnectionProvider _provider;
    private readonly CA.DAL.TenantDbInfo _info;

    /// <summary>Creates the resolver.</summary>
    /// <param name="provider">Execution connection provider.</param>
    public OsmExecConnectionResolver(IOsmExecConnectionProvider provider)
    {
        _provider = provider;
        var builder = new SqlConnectionStringBuilder(provider.GetConnectionString())
        {
            Pooling = true,
            ApplicationName = "CA.OSM.Execution"
        };
        _info = new CA.DAL.TenantDbInfo(
            "osm-execution",
            builder.DataSource,
            builder.InitialCatalog,
            builder.ConnectionString,
            builder.ConnectionString);
    }

    /// <inheritdoc />
    public Task<string> GetConnectionStringAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        RequireTenant(tenantId);
        return Task.FromResult(_provider.GetConnectionString());
    }

    /// <inheritdoc />
    public Task<CA.DAL.TenantDbInfo> GetDbInfoAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        RequireTenant(tenantId);
        return Task.FromResult(_info);
    }

    /// <inheritdoc />
    public void Invalidate(string tenantId)
    {
    }

    private static void RequireTenant(string tenantId)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
            throw new InvalidOperationException("TenantId is required.");
    }
}

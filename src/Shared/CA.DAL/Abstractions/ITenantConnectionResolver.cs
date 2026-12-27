namespace CA.DAL;

/// <summary>
/// Resolves the SQL connection string for a tenant database. Implementations must not log the secret.
/// </summary>
public interface ITenantConnectionResolver
{
    /// <summary>Returns the primary connection string of <paramref name="tenantId"/>.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The primary connection string.</returns>
    Task<string> GetConnectionStringAsync(string tenantId, CancellationToken cancellationToken = default);

    /// <summary>Returns cached routing information for <paramref name="tenantId"/>.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>Primary and read-only routing for the tenant.</returns>
    Task<TenantDbInfo> GetDbInfoAsync(string tenantId, CancellationToken cancellationToken = default);

    /// <summary>Drops cached routing information for <paramref name="tenantId"/>.</summary>
    /// <param name="tenantId">Tenant key.</param>
    void Invalidate(string tenantId);
}

/// <summary>Cached routing information for one tenant database.</summary>
public sealed class TenantDbInfo
{
    private readonly string _primary;
    private readonly string _readOnly;

    /// <summary>Creates routing information for a tenant.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="server">Primary server name.</param>
    /// <param name="database">Database name.</param>
    /// <param name="primaryConnectionString">Normalized primary connection string.</param>
    /// <param name="readOnlyConnectionString">Normalized read-only connection string.</param>
    public TenantDbInfo(
        string tenantId,
        string server,
        string database,
        string primaryConnectionString,
        string readOnlyConnectionString)
    {
        TenantId = tenantId;
        Server = server;
        Database = database;
        _primary = primaryConnectionString;
        _readOnly = readOnlyConnectionString;
    }

    /// <summary>Tenant key.</summary>
    public string TenantId { get; }

    /// <summary>Primary server name.</summary>
    public string Server { get; }

    /// <summary>Database name.</summary>
    public string Database { get; }

    /// <summary>Returns the connection string for <paramref name="role"/>.</summary>
    /// <param name="role">Requested role.</param>
    /// <returns>The normalized connection string.</returns>
    public string GetConnectionString(DbRole role) => role switch
    {
        DbRole.Primary => _primary,
        DbRole.ReadOnly => _readOnly,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown database role.")
    };

    /// <summary>Returns a description without credentials.</summary>
    /// <returns>Tenant, server, and database.</returns>
    public override string ToString() => $"{TenantId}:{Server}/{Database}";
}

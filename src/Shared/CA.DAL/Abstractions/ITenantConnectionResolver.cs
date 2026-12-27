namespace CA.DAL;

/// <summary>
/// Resolves the SQL connection string for a tenant database. Implementations must not log the secret.
/// </summary>
public interface ITenantConnectionResolver
{
    /// <summary>Returns the connection string of <paramref name="tenantId"/>.</summary>
    Task<string> GetConnectionStringAsync(string tenantId, CancellationToken cancellationToken = default);
}

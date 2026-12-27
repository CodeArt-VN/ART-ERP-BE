using System.Data.Common;

namespace CA.DAL;

/// <summary>
/// Opens a database connection for the current tenant. Implementations may later target PostgreSQL.
/// </summary>
public interface IDbConnectionFactory
{
    /// <summary>Opens a connection for the current tenant using <see cref="ITenantContext.DbRole"/>.</summary>
    /// <param name="cancellationToken">Cancels opening the connection.</param>
    /// <returns>An open connection. The caller must dispose it.</returns>
    Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens a connection for the current tenant on the given <paramref name="role"/>.</summary>
    /// <param name="role">Primary or read-only role.</param>
    /// <param name="cancellationToken">Cancels opening the connection.</param>
    /// <returns>An open connection. The caller must dispose it.</returns>
    Task<DbConnection> OpenConnectionAsync(DbRole role, CancellationToken cancellationToken = default);
}

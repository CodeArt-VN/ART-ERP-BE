using System.Data.Common;

namespace CA.DAL;

/// <summary>
/// Opens a database connection for the current tenant. Implementations may later target PostgreSQL.
/// </summary>
public interface IDbConnectionFactory
{
    /// <summary>Opens a connection for the current tenant.</summary>
    Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default);
}

using System.Data.Common;

namespace ART.ERP.DAL;

/// <summary>
/// Opens a database connection for the current tenant. Implementations may later target PostgreSQL.
/// </summary>
public interface IDbConnectionFactory
{
    /// <summary>Creates a closed connection for the current tenant.</summary>
    DbConnection CreateConnection();

    /// <summary>Opens a connection for the current tenant.</summary>
    Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default);
}

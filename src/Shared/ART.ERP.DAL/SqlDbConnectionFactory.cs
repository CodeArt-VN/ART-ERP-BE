using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace ART.ERP.DAL;

/// <summary>
/// SQL Server connection factory bound to <see cref="ITenantContext"/>.
/// </summary>
public sealed class SqlDbConnectionFactory : IDbConnectionFactory
{
    private readonly ITenantContext _tenantContext;

    public SqlDbConnectionFactory(ITenantContext tenantContext)
    {
        _tenantContext = tenantContext;
    }

    /// <inheritdoc />
    public DbConnection CreateConnection()
    {
        if (string.IsNullOrWhiteSpace(_tenantContext.ConnectionString))
        {
            throw new InvalidOperationException("Tenant connection string is empty.");
        }

        return new SqlConnection(_tenantContext.ConnectionString);
    }

    /// <inheritdoc />
    public async Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = CreateConnection();
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}

using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace CA.DAL;

/// <summary>
/// SQL Server connection factory bound to <see cref="ITenantContext"/>.
/// </summary>
public sealed class SqlDbConnectionFactory : IDbConnectionFactory
{
    private readonly ITenantContext _tenantContext;
    private readonly ITenantConnectionResolver _resolver;

    public SqlDbConnectionFactory(ITenantContext tenantContext, ITenantConnectionResolver resolver)
    {
        _tenantContext = tenantContext;
        _resolver = resolver;
    }

    /// <inheritdoc />
    public async Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connectionString = await _resolver
            .GetConnectionStringAsync(_tenantContext.TenantId, cancellationToken)
            .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Tenant connection string is empty.");
        }

        var connection = new SqlConnection(connectionString);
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

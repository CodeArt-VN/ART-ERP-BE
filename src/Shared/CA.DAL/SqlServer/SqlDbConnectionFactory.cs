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

    /// <summary>Creates a connection factory for the current tenant.</summary>
    /// <param name="tenantContext">Current tenant.</param>
    /// <param name="resolver">Tenant routing resolver.</param>
    public SqlDbConnectionFactory(ITenantContext tenantContext, ITenantConnectionResolver resolver)
    {
        _tenantContext = tenantContext;
        _resolver = resolver;
    }

    /// <inheritdoc />
    public Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
        => OpenConnectionAsync(_tenantContext.DbRole, cancellationToken);

    /// <inheritdoc />
    public async Task<DbConnection> OpenConnectionAsync(DbRole role, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var info = await _resolver.GetDbInfoAsync(_tenantContext.TenantId, cancellationToken).ConfigureAwait(false);
        var connectionString = info.GetConnectionString(role);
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

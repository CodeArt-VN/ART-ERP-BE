using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CA.DAL;

/// <summary>
/// Maps <c>TenantId</c> to a tenant database. Catalog lookup is used for numeric ids;
/// <c>Tenant:DefaultId</c> maps to <c>ConnectionStrings:Default</c>.
/// </summary>
internal sealed class SqlTenantConnectionResolver : ITenantConnectionResolver
{
    private readonly IConfiguration _configuration;
    private readonly IMemoryCache _cache;
    private readonly DalOptions _options;
    private readonly ILogger<SqlTenantConnectionResolver> _logger;

    public SqlTenantConnectionResolver(
        IConfiguration configuration,
        IMemoryCache cache,
        IOptions<DalOptions> options,
        ILogger<SqlTenantConnectionResolver> logger)
    {
        _configuration = configuration;
        _cache = cache;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<string> GetConnectionStringAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            throw new InvalidOperationException("TenantId is required.");
        }

        var cacheKey = "ca.dal.tenant-cs:" + tenantId;
        if (_cache.TryGetValue(cacheKey, out string? cached) && !string.IsNullOrWhiteSpace(cached))
        {
            return cached;
        }

        var connectionString = ApplyPoolSettings(await ResolveUncachedAsync(tenantId, cancellationToken).ConfigureAwait(false));
        var ttl = TimeSpan.FromMinutes(Math.Max(1, _options.TenantCacheMinutes));
        _cache.Set(cacheKey, connectionString, ttl);
        return connectionString;
    }

    private async Task<string> ResolveUncachedAsync(string tenantId, CancellationToken cancellationToken)
    {
        var defaultId = _configuration["Tenant:DefaultId"];
        var defaultCs = _configuration.GetConnectionString("Default");
        if (!string.IsNullOrWhiteSpace(defaultId)
            && string.Equals(tenantId, defaultId, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(defaultCs))
        {
            return defaultCs;
        }

        var catalog = _configuration.GetConnectionString("Catalog")
            ?? _configuration.GetConnectionString("TenantManagement");
        if (string.IsNullOrWhiteSpace(catalog))
        {
            throw new InvalidOperationException($"Cannot resolve a database for tenant '{tenantId}'.");
        }

        if (!int.TryParse(tenantId, out var id) || id <= 0)
        {
            throw new InvalidOperationException($"TenantId '{tenantId}' is invalid.");
        }

        await using var connection = new SqlConnection(catalog);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TOP (1) d.ServerName, d.DatabaseName
            FROM dbo.Tenant t
            INNER JOIN dbo.TenantDatabase d ON d.TenantId = t.Id AND d.Status = 1
            WHERE t.Id = @id AND t.IsDeleted = 0 AND t.Status = 1
            """;
        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"Tenant '{tenantId}' has no active database.");
        }

        var server = reader.IsDBNull(0) ? null : reader.GetString(0);
        var database = reader.GetString(1);
        if (string.IsNullOrWhiteSpace(database))
        {
            throw new InvalidOperationException($"Tenant '{tenantId}' has no active database.");
        }

        var builder = new SqlConnectionStringBuilder(catalog)
        {
            InitialCatalog = database
        };
        if (!string.IsNullOrWhiteSpace(server))
        {
            builder.DataSource = server;
        }

        _logger.LogDebug("Resolved tenant database TenantId={TenantId} Database={Database}", tenantId, database);
        return builder.ConnectionString;
    }

    private string ApplyPoolSettings(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(builder.ApplicationName) || builder.ApplicationName == ".Net SqlClient Data Provider")
        {
            builder.ApplicationName = "CA.DAL";
        }

        if (_options.MaxPoolSize > 0)
        {
            builder.MaxPoolSize = _options.MaxPoolSize;
        }

        return builder.ConnectionString;
    }
}

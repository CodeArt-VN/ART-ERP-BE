using System.Collections.Concurrent;
using System.Data;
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
internal sealed class SqlTenantConnectionResolver : ITenantConnectionResolver, IDisposable
{
    private readonly IConfiguration _configuration;
    private readonly MemoryCache _cache;
    private readonly ConcurrentDictionary<string, Lazy<Task<TenantDbInfo>>> _inflight = new(StringComparer.Ordinal);
    private readonly DalOptions _options;
    private readonly ILogger<SqlTenantConnectionResolver> _logger;
    private readonly Dictionary<string, string> _readOnlyServers;
    private string? _catalog;

    public SqlTenantConnectionResolver(
        IConfiguration configuration,
        IOptions<DalOptions> options,
        ILogger<SqlTenantConnectionResolver> logger)
    {
        _configuration = configuration;
        _options = options.Value;
        _logger = logger;
        _cache = new MemoryCache(new MemoryCacheOptions
        {
            SizeLimit = Math.Max(1, _options.TenantCacheMaxEntries)
        });
        _readOnlyServers = new Dictionary<string, string>(
            _options.ReadOnlyServers ?? [],
            StringComparer.OrdinalIgnoreCase);
    }

    public async Task<string> GetConnectionStringAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        var info = await GetDbInfoAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return info.GetConnectionString(DbRole.Primary);
    }

    public async Task<TenantDbInfo> GetDbInfoAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            throw new InvalidOperationException("TenantId is required.");
        }

        if (_cache.TryGetValue(tenantId, out TenantDbInfo? cached) && cached is not null)
        {
            return cached;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var load = _inflight.GetOrAdd(tenantId, CreateLoad).Value;
        try
        {
            return await load.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!load.IsCompleted)
        {
            _ = load.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            throw;
        }
    }

    private Lazy<Task<TenantDbInfo>> CreateLoad(string tenantId)
    {
        Lazy<Task<TenantDbInfo>>? load = null;
        load = new Lazy<Task<TenantDbInfo>>(() => LoadAsync(tenantId, load!), LazyThreadSafetyMode.ExecutionAndPublication);
        return load;
    }

    public void Invalidate(string tenantId)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            return;
        }

        _inflight.TryRemove(tenantId, out _);
        _cache.Remove(tenantId);
    }

    public void Dispose() => _cache.Dispose();

    private async Task<TenantDbInfo> LoadAsync(string tenantId, Lazy<Task<TenantDbInfo>> self)
    {
        try
        {
            if (_cache.TryGetValue(tenantId, out TenantDbInfo? cached) && cached is not null)
            {
                return cached;
            }

            // Shared by every waiter, so it is bounded by the command timeout instead of one caller's token.
            var info = await ResolveUncachedAsync(tenantId, CancellationToken.None).ConfigureAwait(false);
            if (_inflight.TryGetValue(tenantId, out var current) && ReferenceEquals(current, self))
            {
                var ttl = TimeSpan.FromMinutes(Math.Max(1, _options.TenantCacheMinutes));
                _cache.Set(tenantId, info, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = ttl + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 10_000)),
                    Size = 1
                });
            }

            return info;
        }
        finally
        {
            _inflight.TryRemove(new KeyValuePair<string, Lazy<Task<TenantDbInfo>>>(tenantId, self));
        }
    }

    private async Task<TenantDbInfo> ResolveUncachedAsync(string tenantId, CancellationToken cancellationToken)
    {
        var defaultId = _configuration["Tenant:DefaultId"];
        var defaultCs = _configuration.GetConnectionString("Default");
        if (!string.IsNullOrWhiteSpace(defaultId)
            && string.Equals(tenantId, defaultId, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(defaultCs))
        {
            return BuildInfo(tenantId, defaultCs, _configuration.GetConnectionString("ReadOnly"));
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

        _catalog ??= Normalize(new SqlConnectionStringBuilder(catalog), DbRole.Primary);
        await using var connection = new SqlConnection(_catalog);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        using var activity = DalTelemetry.Start("ResolveTenant", tenantId, DbRole.Primary);
        var (server, database) = await DalTelemetry.TrackAsync(
            activity, _logger, _options, "ResolveTenant", tenantId, DbRole.Primary, cancellationToken,
            () => ReadCatalogAsync(connection, tenantId, id, cancellationToken)).ConfigureAwait(false);

        var builder = new SqlConnectionStringBuilder(catalog)
        {
            InitialCatalog = database
        };
        if (!string.IsNullOrWhiteSpace(server))
        {
            builder.DataSource = server;
        }

        _logger.LogDebug("Resolved tenant database TenantId={TenantId} Database={Database}", tenantId, database);
        return BuildInfo(tenantId, builder.ConnectionString, readOnlyOverride: null);
    }

    private async Task<(string? Server, string Database)> ReadCatalogAsync(
        SqlConnection connection,
        string tenantId,
        int id,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandTimeout = Math.Max(1, _options.CommandTimeoutSeconds);
        command.CommandText = """
            SELECT TOP (1) d.ServerName, d.DatabaseName
            FROM dbo.Tenant t
            INNER JOIN dbo.TenantDatabase d ON d.TenantId = t.Id AND d.Status = 1
            WHERE t.Id = @id AND t.IsDeleted = 0 AND t.Status = 1
            """;
        command.Parameters.Add("@id", SqlDbType.Int).Value = id;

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

        return (server, database);
    }

    private TenantDbInfo BuildInfo(string tenantId, string connectionString, string? readOnlyOverride)
    {
        var primaryBuilder = new SqlConnectionStringBuilder(connectionString);
        var server = primaryBuilder.DataSource;
        var database = primaryBuilder.InitialCatalog;
        var primary = Normalize(primaryBuilder, DbRole.Primary);

        string readOnly;
        if (!string.IsNullOrWhiteSpace(readOnlyOverride))
        {
            readOnly = Normalize(new SqlConnectionStringBuilder(readOnlyOverride), DbRole.ReadOnly);
        }
        else if (ResolveReplica(server) is { } replica)
        {
            readOnly = Normalize(new SqlConnectionStringBuilder(connectionString) { DataSource = replica }, DbRole.ReadOnly);
        }
        else if (_options.UseReadOnlyIntent)
        {
            readOnly = Normalize(new SqlConnectionStringBuilder(connectionString), DbRole.ReadOnly);
        }
        else
        {
            // No replica configured: share the primary pool instead of doubling connections to the same server.
            readOnly = primary;
        }

        return new TenantDbInfo(tenantId, server, database, primary, readOnly);
    }

    private string? ResolveReplica(string server)
    {
        if (_readOnlyServers.TryGetValue(server, out var mapped) && !string.IsNullOrWhiteSpace(mapped))
        {
            return mapped.Trim();
        }

        return string.IsNullOrWhiteSpace(_options.ReadOnlyServer) ? null : _options.ReadOnlyServer.Trim();
    }

    private string Normalize(SqlConnectionStringBuilder builder, DbRole role)
    {
        if (string.IsNullOrWhiteSpace(builder.ApplicationName)
            || builder.ApplicationName.EndsWith("SqlClient Data Provider", StringComparison.Ordinal))
        {
            builder.ApplicationName = role == DbRole.ReadOnly ? "CA.DAL.ReadOnly" : "CA.DAL";
        }

        var maxPool = role == DbRole.ReadOnly
            ? (_options.ReadOnlyMaxPoolSize > 0 ? _options.ReadOnlyMaxPoolSize : 15)
            : (_options.MaxPoolSize > 0 ? _options.MaxPoolSize : 30);

        builder.Pooling = true;
        builder.MinPoolSize = 0;
        builder.MaxPoolSize = maxPool;
        builder.ConnectTimeout = _options.ConnectTimeoutSeconds > 0 ? _options.ConnectTimeoutSeconds : 5;
        builder.ConnectRetryCount = Math.Min(builder.ConnectRetryCount, 1);
        builder.CommandTimeout = Math.Max(1, _options.CommandTimeoutSeconds);
        if (role == DbRole.ReadOnly)
        {
            builder.ApplicationIntent = ApplicationIntent.ReadOnly;
        }

        return builder.ConnectionString;
    }
}

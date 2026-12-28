using System.Data;
using System.Data.Common;
using System.Diagnostics;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CA.DAL;

/// <summary>
/// Dapper-backed <see cref="IDataAccess"/> with tenant connections, ambient transactions, and SQL Server bulk helpers.
/// One instance is not safe for concurrent use.
/// </summary>
public sealed class DapperDataAccess : IDataAccess
{
    private const int CleanupTimeoutSeconds = 5;

    private readonly IDbConnectionFactory _connectionFactory;
    private readonly ITenantContext _tenantContext;
    private readonly TenantQueryCache _cache;
    private readonly DalOptions _options;
    private readonly ILogger<DapperDataAccess> _logger;
    private readonly CancellationToken _fallbackToken;
    private DbConnection? _connection;
    private DbTransaction? _transaction;
    private List<Action>? _pendingInvalidations;
    private int _busy;
    private int _txOp;
    private bool _disposed;

    internal DapperDataAccess(
        IDbConnectionFactory connectionFactory,
        ITenantContext tenantContext,
        TenantQueryCache cache,
        IOptions<DalOptions> options,
        ILogger<DapperDataAccess> logger)
    {
        _connectionFactory = connectionFactory;
        _tenantContext = tenantContext;
        _cache = cache;
        _options = options.Value;
        _logger = logger;
        _fallbackToken = (tenantContext as RequestTenantContext)?.RequestAborted ?? CancellationToken.None;
    }

    /// <inheritdoc />
    public string TenantId => _tenantContext.TenantId;

    /// <inheritdoc />
    public DalOptions Options => _options;

    /// <inheritdoc />
    public Task<IReadOnlyList<T>> QueryAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null,
        DbRole? role = null)
    {
        RequireSql(sql);
        var target = ResolveRole(role ?? _tenantContext.DbRole);
        return ExecuteScopedAsync("Query", target, QueryTimeout(target, commandTimeout), cancellationToken, async lease =>
        {
            var rows = await lease.Connection.QueryAsync<T>(CreateCommand(sql, param, lease)).ConfigureAwait(false);
            return (IReadOnlyList<T>)rows.AsList();
        });
    }

    /// <inheritdoc />
    public Task<T?> QueryFirstOrDefaultAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null,
        DbRole? role = null)
    {
        RequireSql(sql);
        var target = ResolveRole(role ?? _tenantContext.DbRole);
        return ExecuteScopedAsync("QueryFirst", target, QueryTimeout(target, commandTimeout), cancellationToken, lease =>
            lease.Connection.QueryFirstOrDefaultAsync<T>(CreateCommand(sql, param, lease)));
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<T>> QueryCachedAsync<T>(
        string cacheKey,
        string sql,
        object? param = null,
        TimeSpan? ttl = null,
        DbRole? role = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null)
    {
        ThrowIfDisposed();
        RequireSql(sql);
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheKey);
        if (_transaction is not null)
        {
            return QueryAsync<T>(sql, param, cancellationToken, commandTimeout, role);
        }

        return _cache.GetOrCreateAsync<IReadOnlyList<T>>(
            _tenantContext.TenantId,
            cacheKey,
            ttl,
            async ct =>
            {
                var rows = await QueryAsync<T>(sql, param, ct, commandTimeout, role).ConfigureAwait(false);
                return Array.AsReadOnly(rows as T[] ?? rows.ToArray());
            },
            ResolveToken(cancellationToken));
    }

    /// <inheritdoc />
    public Task<T?> QueryFirstOrDefaultCachedAsync<T>(
        string cacheKey,
        string sql,
        object? param = null,
        TimeSpan? ttl = null,
        DbRole? role = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null)
    {
        ThrowIfDisposed();
        RequireSql(sql);
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheKey);
        if (_transaction is not null)
        {
            return QueryFirstOrDefaultAsync<T>(sql, param, cancellationToken, commandTimeout, role);
        }

        return _cache.GetOrCreateAsync<T?>(
            _tenantContext.TenantId,
            cacheKey,
            ttl,
            ct => QueryFirstOrDefaultAsync<T>(sql, param, ct, commandTimeout, role),
            ResolveToken(cancellationToken));
    }

    /// <inheritdoc />
    public void InvalidateCache(string cacheKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheKey);
        var tenantId = _tenantContext.TenantId;
        ScheduleInvalidation(() => _cache.Invalidate(tenantId, cacheKey));
    }

    /// <inheritdoc />
    public void InvalidateCachePrefix(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        var tenantId = _tenantContext.TenantId;
        ScheduleInvalidation(() => _cache.InvalidatePrefix(tenantId, prefix));
    }

    /// <inheritdoc />
    public Task<int> ExecuteAsync(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null)
    {
        RequireSql(sql);
        return ExecuteScopedAsync("Execute", DbRole.Primary, QueryTimeout(DbRole.Primary, commandTimeout), cancellationToken, lease =>
            lease.Connection.ExecuteAsync(CreateCommand(sql, param, lease)));
    }

    /// <inheritdoc />
    public Task<T?> ExecuteScalarAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null,
        DbRole? role = null)
    {
        RequireSql(sql);
        var target = ResolveRole(role ?? DbRole.Primary);
        return ExecuteScopedAsync("ExecuteScalar", target, QueryTimeout(target, commandTimeout), cancellationToken, lease =>
            lease.Connection.ExecuteScalarAsync<T>(CreateCommand(sql, param, lease)));
    }

    /// <inheritdoc />
    public async Task<IDalTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        cancellationToken = ResolveToken(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (_transaction is not null || _connection is not null)
        {
            throw new InvalidOperationException("A connection or transaction is already active on this data access scope.");
        }

        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            throw new InvalidOperationException("IDataAccess does not support concurrent operations.");
        }

        var tenantId = _tenantContext.TenantId;
        using var activity = DalTelemetry.Start("BeginTransaction", tenantId, DbRole.Primary);
        DbConnection? connection = null;
        try
        {
            connection = await OpenAsync(activity, "BeginTransaction", tenantId, DbRole.Primary, cancellationToken)
                .ConfigureAwait(false);
            var opened = connection;
            var transaction = await DalTelemetry.TrackAsync(
                activity, _logger, _options, "BeginTransaction", tenantId, DbRole.Primary, cancellationToken,
                async () => await opened.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            _connection = connection;
            _transaction = transaction;
            return new DalTransaction(this);
        }
        catch
        {
            if (connection is not null)
            {
                await connection.DisposeAsync().ConfigureAwait(false);
            }

            _connection = null;
            _transaction = null;
            Interlocked.Exchange(ref _busy, 0);
            throw;
        }
    }

    /// <inheritdoc />
    public Task<int> BulkInsertAsync<T>(
        string tableName,
        IEnumerable<T> items,
        int batchSize = 5000,
        string[]? columns = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        var quotedTable = SqlIdentifier.Quote(tableName);
        var map = TypeColumnMap.For<T>(columns);
        if (IsEmpty(items))
        {
            return Task.FromResult(0);
        }

        return ExecuteScopedAsync("BulkInsert", DbRole.Primary, BulkTimeout(commandTimeout), cancellationToken, async lease =>
        {
            if (lease.Transaction is not null)
            {
                return await WriteBulkAsync(lease, quotedTable, items, map, batchSize, lease.Transaction).ConfigureAwait(false);
            }

            await using var localTx = await lease.Connection.BeginTransactionAsync(lease.CancellationToken).ConfigureAwait(false);
            try
            {
                var copied = await WriteBulkAsync(lease, quotedTable, items, map, batchSize, localTx).ConfigureAwait(false);
                await localTx.CommitAsync(lease.CancellationToken).ConfigureAwait(false);
                return copied;
            }
            catch
            {
                await TryRollbackAsync(localTx).ConfigureAwait(false);
                throw;
            }
        });
    }

    /// <inheritdoc />
    public Task<int> BulkUpdateAsync<T>(
        string tableName,
        IEnumerable<T> items,
        string[] keyColumns,
        string[] updateColumns,
        int batchSize = 5000,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        ValidateKeysAndUpdates(keyColumns, updateColumns);
        var map = TypeColumnMap.For<T>(DistinctColumns(keyColumns, updateColumns));
        var quotedTable = SqlIdentifier.Quote(tableName);
        if (IsEmpty(items))
        {
            return Task.FromResult(0);
        }

        return ExecuteScopedAsync("BulkUpdate", DbRole.Primary, BulkTimeout(commandTimeout), cancellationToken, async lease =>
        {
            var quotedTemp = SqlIdentifier.QuoteTempTable(NewTempTableName());
            await CreateTempTableAsync(lease, quotedTemp, map.ColumnNames, map.FieldTypes, keyColumns).ConfigureAwait(false);
            try
            {
                if (await WriteBulkAsync(lease, quotedTemp, items, map, batchSize, lease.Transaction).ConfigureAwait(false) == 0)
                {
                    return 0;
                }

                var sql = IndexTempTable(quotedTemp, keyColumns, unique: true) +
                    $"UPDATE t SET {SetClause(updateColumns)} FROM {quotedTable} AS t INNER JOIN {quotedTemp} AS s ON {JoinKeys(keyColumns)};";
                return await lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease)).ConfigureAwait(false);
            }
            finally
            {
                await DropTempTableAsync(lease, quotedTemp).ConfigureAwait(false);
            }
        });
    }

    /// <inheritdoc />
    public Task<int> BulkMergeAsync<T>(
        string tableName,
        IEnumerable<T> items,
        string[] keyColumns,
        string[] updateColumns,
        int batchSize = 5000,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        ValidateKeysAndUpdates(keyColumns, updateColumns);
        var allMap = TypeColumnMap.For<T>(columns: null);
        foreach (var key in keyColumns.Concat(updateColumns))
        {
            _ = allMap.IndexOf(key);
        }

        var quotedTable = SqlIdentifier.Quote(tableName);
        if (IsEmpty(items))
        {
            return Task.FromResult(0);
        }

        return ExecuteScopedAsync("BulkMerge", DbRole.Primary, BulkTimeout(commandTimeout), cancellationToken, async lease =>
        {
            var quotedTemp = SqlIdentifier.QuoteTempTable(NewTempTableName());
            await CreateTempTableAsync(lease, quotedTemp, allMap.ColumnNames, allMap.FieldTypes, keyColumns).ConfigureAwait(false);
            try
            {
                if (await WriteBulkAsync(lease, quotedTemp, items, allMap, batchSize, lease.Transaction).ConfigureAwait(false) == 0)
                {
                    return 0;
                }

                var insertCols = string.Join(", ", allMap.ColumnNames.Select(SqlIdentifier.QuotePart));
                var insertVals = string.Join(", ", allMap.ColumnNames.Select(c => "s." + SqlIdentifier.QuotePart(c)));
                var sql = IndexTempTable(quotedTemp, keyColumns, unique: true) +
                    $"MERGE {quotedTable} WITH (HOLDLOCK) AS t " +
                    $"USING {quotedTemp} AS s ON {JoinKeys(keyColumns)} " +
                    $"WHEN MATCHED THEN UPDATE SET {SetClause(updateColumns)} " +
                    $"WHEN NOT MATCHED THEN INSERT ({insertCols}) VALUES ({insertVals});";

                return await lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease)).ConfigureAwait(false);
            }
            finally
            {
                await DropTempTableAsync(lease, quotedTemp).ConfigureAwait(false);
            }
        });
    }

    /// <inheritdoc />
    public Task<int> BulkDeleteAsync<TKey>(
        string tableName,
        string keyColumn,
        IEnumerable<TKey> ids,
        int chunkSize = 1000,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chunkSize);
        var quotedTable = SqlIdentifier.Quote(tableName);
        var quotedKey = SqlIdentifier.QuotePart(keyColumn);
        var keyType = SqlClrTypeMap.ToSqlType(typeof(TKey), forKey: true);
        if (IsEmpty(ids))
        {
            return Task.FromResult(0);
        }

        return ExecuteScopedAsync("BulkDelete", DbRole.Primary, BulkTimeout(commandTimeout), cancellationToken, async lease =>
        {
            var quotedTemp = SqlIdentifier.QuoteTempTable(NewTempTableName());
            await lease.Connection.ExecuteAsync(
                CreateCommand($"CREATE TABLE {quotedTemp} ({quotedKey} {keyType} NOT NULL);", null, lease)).ConfigureAwait(false);
            try
            {
                var map = TypeColumnMap.For<KeyRow<TKey>>(null);
                var rows = ids.Select(static id => new KeyRow<TKey>(id));
                var copied = await WriteBulkAsync(lease, quotedTemp, rows, map, chunkSize, lease.Transaction, [keyColumn])
                    .ConfigureAwait(false);
                if (copied == 0)
                {
                    return 0;
                }

                var sql = IndexTempTable(quotedTemp, [keyColumn], unique: false) +
                    $"DELETE t FROM {quotedTable} AS t WHERE EXISTS (SELECT 1 FROM {quotedTemp} AS s WHERE s.{quotedKey} = t.{quotedKey});";
                return await lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease)).ConfigureAwait(false);
            }
            finally
            {
                await DropTempTableAsync(lease, quotedTemp).ConfigureAwait(false);
            }
        });
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            await ClearTransactionAsync(commit: false, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
            Interlocked.Exchange(ref _txOp, 0);
        }
    }

    private async Task<int> WriteBulkAsync<T>(
        ConnectionLease lease,
        string destinationTable,
        IEnumerable<T> items,
        TypeColumnMap<T> map,
        int batchSize,
        IDbTransaction? transaction,
        string[]? destinationColumnOverrides = null)
    {
        if (lease.Connection is not SqlConnection sqlConnection)
        {
            throw new NotSupportedException("Bulk operations currently require SQL Server.");
        }

        var destinationColumns = destinationColumnOverrides ?? map.ColumnNames;
        using var reader = new ObjectDataReader<T>(items, map);
        using var bulk = new SqlBulkCopy(
            sqlConnection,
            SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.KeepNulls,
            transaction as SqlTransaction)
        {
            DestinationTableName = destinationTable,
            BatchSize = Math.Min(batchSize, Math.Max(1, _options.BulkChunkSize)),
            EnableStreaming = true,
            BulkCopyTimeout = lease.CommandTimeout
        };

        for (var i = 0; i < map.ColumnNames.Length; i++)
        {
            bulk.ColumnMappings.Add(map.ColumnNames[i], destinationColumns[i]);
        }

        await bulk.WriteToServerAsync(reader, lease.CancellationToken).ConfigureAwait(false);
        return reader.RowsRead;
    }

    private static Task CreateTempTableAsync(
        ConnectionLease lease,
        string quotedTemp,
        string[] columnNames,
        Type[] fieldTypes,
        string[] keyColumns)
    {
        var keySet = new HashSet<string>(keyColumns, StringComparer.OrdinalIgnoreCase);
        var columns = new string[columnNames.Length];
        for (var i = 0; i < columnNames.Length; i++)
        {
            var isKey = keySet.Contains(columnNames[i]);
            var sqlType = SqlClrTypeMap.ToSqlType(fieldTypes[i], isKey);
            var nullability = isKey ? "NOT NULL" : "NULL";
            columns[i] = $"{SqlIdentifier.QuotePart(columnNames[i])} {sqlType} {nullability}";
        }

        var sql = $"CREATE TABLE {quotedTemp} ({string.Join(", ", columns)});";
        return lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease));
    }

    private static string IndexTempTable(string quotedTemp, string[] keyColumns, bool unique)
    {
        var indexCols = string.Join(", ", keyColumns.Select(SqlIdentifier.QuotePart));
        return $"CREATE {(unique ? "UNIQUE " : string.Empty)}CLUSTERED INDEX [IX_TempKeys] ON {quotedTemp} ({indexCols});";
    }

    private async Task DropTempTableAsync(ConnectionLease lease, string quotedTemp)
    {
        // Closing an owned connection returns it to the pool, where the reset drops local temp tables.
        if (lease.OwnsConnection || lease.Connection.State != ConnectionState.Open)
        {
            return;
        }

        try
        {
            var command = new CommandDefinition(
                $"DROP TABLE IF EXISTS {quotedTemp};",
                null,
                lease.Transaction,
                commandTimeout: CleanupTimeoutSeconds,
                cancellationToken: CancellationToken.None);
            await lease.Connection.ExecuteAsync(command).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to drop temp table TenantId={TenantId} TraceId={TraceId}",
                _tenantContext.TenantId,
                Activity.Current?.TraceId.ToString());
        }
    }

    private async Task<T> ExecuteScopedAsync<T>(
        string operation,
        DbRole role,
        int commandTimeout,
        CancellationToken cancellationToken,
        Func<ConnectionLease, Task<T>> action)
    {
        cancellationToken = ResolveToken(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        using var op = Enter();
        var tenantId = _tenantContext.TenantId;
        if (_connection is not null)
        {
            role = DbRole.Primary;
        }

        using var activity = DalTelemetry.Start(operation, tenantId, role);
        var lease = _connection is not null
            ? new ConnectionLease(_connection, _transaction, ownsConnection: false, commandTimeout, cancellationToken)
            : new ConnectionLease(
                await OpenAsync(activity, operation, tenantId, role, cancellationToken).ConfigureAwait(false),
                transaction: null,
                ownsConnection: true,
                commandTimeout,
                cancellationToken);
        try
        {
            return await DalTelemetry.TrackAsync(
                activity, _logger, _options, operation, tenantId, role, cancellationToken, () => action(lease))
                .ConfigureAwait(false);
        }
        finally
        {
            await lease.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task<DbConnection> OpenAsync(
        Activity? activity,
        string operation,
        string tenantId,
        DbRole role,
        CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            var connection = await _connectionFactory.OpenConnectionAsync(role, cancellationToken).ConfigureAwait(false);
            activity?.SetTag("db.connection_wait_ms", Math.Round(Stopwatch.GetElapsedTime(start).TotalMilliseconds, 2));
            return connection;
        }
        catch (Exception ex)
        {
            DalTelemetry.ReportOpenFailure(
                activity, _logger, operation, tenantId, role, Stopwatch.GetElapsedTime(start).TotalMilliseconds, ex, cancellationToken);
            throw;
        }
    }

    private static CommandDefinition CreateCommand(string sql, object? param, ConnectionLease lease)
        => new(
            sql,
            param,
            lease.Transaction,
            commandTimeout: lease.CommandTimeout,
            cancellationToken: lease.CancellationToken);

    private CancellationToken ResolveToken(CancellationToken cancellationToken)
        => cancellationToken.CanBeCanceled ? cancellationToken : _fallbackToken;

    private DbRole ResolveRole(DbRole role) => _connection is not null ? DbRole.Primary : role;

    private int QueryTimeout(DbRole role, int? commandTimeout)
        => ResolveTimeout(commandTimeout, role == DbRole.ReadOnly ? _options.ReportCommandTimeoutSeconds : _options.CommandTimeoutSeconds);

    private int BulkTimeout(int? commandTimeout) => ResolveTimeout(commandTimeout, _options.BulkCommandTimeoutSeconds);

    private static int ResolveTimeout(int? requested, int fallback)
    {
        if (requested is { } value)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, "commandTimeout");
            return value;
        }

        return Math.Max(1, fallback);
    }

    private void ScheduleInvalidation(Action invalidate)
    {
        ThrowIfDisposed();
        if (_transaction is not null)
        {
            (_pendingInvalidations ??= []).Add(invalidate);
            return;
        }

        invalidate();
    }

    private async Task TryRollbackAsync(DbTransaction transaction)
    {
        try
        {
            if (transaction.Connection is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Rollback failed TenantId={TenantId}", _tenantContext.TenantId);
        }
    }

    private OpLease Enter()
    {
        ThrowIfDisposed();
        if (_transaction is not null)
        {
            if (Interlocked.CompareExchange(ref _txOp, 1, 0) != 0)
            {
                throw new InvalidOperationException("IDataAccess does not support concurrent operations.");
            }

            return new OpLease(this, txOp: true);
        }

        if (_connection is not null)
        {
            throw new InvalidOperationException("A connection is open without an active transaction.");
        }

        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            throw new InvalidOperationException("IDataAccess does not support concurrent operations.");
        }

        return new OpLease(this, txOp: false);
    }

    private static void RequireSql(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            throw new ArgumentException("SQL is required.", nameof(sql));
        }
    }

    private static bool IsEmpty<T>(IEnumerable<T> items) => items is ICollection<T> { Count: 0 } or IReadOnlyCollection<T> { Count: 0 };

    private static void ValidateKeysAndUpdates(string[] keyColumns, string[] updateColumns)
    {
        if (keyColumns is null || keyColumns.Length == 0)
        {
            throw new ArgumentException("At least one key column is required.", nameof(keyColumns));
        }

        if (updateColumns is null || updateColumns.Length == 0)
        {
            throw new ArgumentException("At least one update column is required.", nameof(updateColumns));
        }
    }

    private static string[] DistinctColumns(string[] keyColumns, string[] updateColumns) =>
        keyColumns.Concat(updateColumns).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static string SetClause(string[] updateColumns) =>
        string.Join(", ", updateColumns.Select(c =>
        {
            var quoted = SqlIdentifier.QuotePart(c);
            return $"t.{quoted} = s.{quoted}";
        }));

    private static string JoinKeys(string[] keyColumns) =>
        string.Join(" AND ", keyColumns.Select(c =>
        {
            var quoted = SqlIdentifier.QuotePart(c);
            return $"t.{quoted} = s.{quoted}";
        }));

    private static string NewTempTableName() => "#Temp_" + Guid.NewGuid().ToString("N");

    private async Task ClearTransactionAsync(bool commit, CancellationToken cancellationToken)
    {
        var transaction = _transaction;
        var connection = _connection;
        var invalidations = _pendingInvalidations;
        _transaction = null;
        _connection = null;
        _pendingInvalidations = null;
        try
        {
            if (transaction is not null)
            {
                try
                {
                    if (commit)
                    {
                        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                    }
                    else if (transaction.Connection is not null)
                    {
                        await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    }
                }
                finally
                {
                    await transaction.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
        finally
        {
            if (connection is not null)
            {
                await connection.DisposeAsync().ConfigureAwait(false);
            }

            // Also after a failed commit, whose outcome may be unknown.
            if (commit && invalidations is not null)
            {
                foreach (var invalidate in invalidations)
                {
                    invalidate();
                }
            }
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private sealed class DalTransaction : IDalTransaction
    {
        private readonly DapperDataAccess _owner;
        private bool _completed;

        public DalTransaction(DapperDataAccess owner)
        {
            _owner = owner;
        }

        public Task CommitAsync(CancellationToken cancellationToken = default) => CompleteAsync(commit: true, cancellationToken);

        public Task RollbackAsync(CancellationToken cancellationToken = default) => CompleteAsync(commit: false, cancellationToken);

        public async ValueTask DisposeAsync()
        {
            if (!_completed)
            {
                await RollbackAsync().ConfigureAwait(false);
            }
        }

        private async Task CompleteAsync(bool commit, CancellationToken cancellationToken)
        {
            if (_completed)
            {
                return;
            }

            _completed = true;
            try
            {
                await _owner.ClearTransactionAsync(commit, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Exchange(ref _owner._busy, 0);
            }
        }
    }

    private readonly struct ConnectionLease : IAsyncDisposable
    {
        public ConnectionLease(
            DbConnection connection,
            DbTransaction? transaction,
            bool ownsConnection,
            int commandTimeout,
            CancellationToken cancellationToken)
        {
            Connection = connection;
            Transaction = transaction;
            OwnsConnection = ownsConnection;
            CommandTimeout = commandTimeout;
            CancellationToken = cancellationToken;
        }

        public DbConnection Connection { get; }

        public DbTransaction? Transaction { get; }

        public bool OwnsConnection { get; }

        public int CommandTimeout { get; }

        public CancellationToken CancellationToken { get; }

        public async ValueTask DisposeAsync()
        {
            if (OwnsConnection)
            {
                await Connection.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private readonly struct OpLease : IDisposable
    {
        private readonly DapperDataAccess _owner;
        private readonly bool _txOp;

        public OpLease(DapperDataAccess owner, bool txOp)
        {
            _owner = owner;
            _txOp = txOp;
        }

        public void Dispose()
        {
            if (_txOp)
            {
                Interlocked.Exchange(ref _owner._txOp, 0);
            }
            else
            {
                Interlocked.Exchange(ref _owner._busy, 0);
            }
        }
    }

    private readonly record struct KeyRow<TKey>(TKey Key);
}

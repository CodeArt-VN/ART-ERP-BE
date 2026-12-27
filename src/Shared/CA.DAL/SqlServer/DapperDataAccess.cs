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
    private static readonly ActivitySource ActivitySource = new("CA.DAL");

    private readonly IDbConnectionFactory _connectionFactory;
    private readonly ITenantContext _tenantContext;
    private readonly DalOptions _options;
    private readonly ILogger<DapperDataAccess> _logger;
    private DbConnection? _connection;
    private DbTransaction? _transaction;
    private int _busy;
    private int _txOp;
    private bool _disposed;

    public DapperDataAccess(
        IDbConnectionFactory connectionFactory,
        ITenantContext tenantContext,
        IOptions<DalOptions> options,
        ILogger<DapperDataAccess> logger)
    {
        _connectionFactory = connectionFactory;
        _tenantContext = tenantContext;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<T>> QueryAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default)
        => ExecuteScopedAsync("Query", cancellationToken, async lease =>
        {
            var rows = await lease.Connection.QueryAsync<T>(CreateCommand(sql, param, lease.Transaction, cancellationToken))
                .ConfigureAwait(false);
            return (IReadOnlyList<T>)rows.AsList();
        });

    /// <inheritdoc />
    public Task<T?> QueryFirstOrDefaultAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default)
        => ExecuteScopedAsync("QueryFirst", cancellationToken, lease =>
            lease.Connection.QueryFirstOrDefaultAsync<T>(CreateCommand(sql, param, lease.Transaction, cancellationToken)));

    /// <inheritdoc />
    public Task<int> ExecuteAsync(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default)
        => ExecuteScopedAsync("Execute", cancellationToken, lease =>
            lease.Connection.ExecuteAsync(CreateCommand(sql, param, lease.Transaction, cancellationToken)));

    /// <inheritdoc />
    public Task<T?> ExecuteScalarAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default)
        => ExecuteScopedAsync("ExecuteScalar", cancellationToken, lease =>
            lease.Connection.ExecuteScalarAsync<T>(CreateCommand(sql, param, lease.Transaction, cancellationToken)));

    /// <inheritdoc />
    public async Task<IDalTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_transaction is not null || _connection is not null)
        {
            throw new InvalidOperationException("A connection or transaction is already active on this data access scope.");
        }

        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            throw new InvalidOperationException("IDataAccess does not support concurrent operations.");
        }

        DbConnection? connection = null;
        try
        {
            connection = await _connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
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
        CancellationToken cancellationToken = default)
        => ExecuteScopedAsync("BulkInsert", cancellationToken, async lease =>
        {
            ArgumentNullException.ThrowIfNull(items);
            if (items is ICollection<T> collection && collection.Count == 0)
            {
                return 0;
            }

            var map = TypeColumnMap.For<T>(columns);
            var quotedTable = SqlIdentifier.Quote(tableName);
            return await WriteBulkChunkedAsync(lease, quotedTable, items, map, batchSize, cancellationToken)
                .ConfigureAwait(false);
        });

    /// <inheritdoc />
    public Task<int> BulkUpdateAsync<T>(
        string tableName,
        IEnumerable<T> items,
        string[] keyColumns,
        string[] updateColumns,
        int batchSize = 5000,
        CancellationToken cancellationToken = default)
        => ExecuteScopedAsync("BulkUpdate", cancellationToken, async lease =>
        {
            ArgumentNullException.ThrowIfNull(items);
            ValidateKeysAndUpdates(keyColumns, updateColumns);
            var columns = DistinctColumns(keyColumns, updateColumns);
            var map = TypeColumnMap.For<T>(columns);
            var quotedTable = SqlIdentifier.Quote(tableName);
            var tempName = NewTempTableName();
            var quotedTemp = SqlIdentifier.QuoteTempTable(tempName);

            await CreateTempTableAsync(lease, quotedTemp, map, keyColumns, cancellationToken).ConfigureAwait(false);
            try
            {
                var copied = await WriteBulkChunkedAsync(lease, quotedTemp, items, map, batchSize, cancellationToken)
                    .ConfigureAwait(false);
                if (copied == 0)
                {
                    return 0;
                }

                var setClause = string.Join(", ", updateColumns.Select(c =>
                {
                    var quoted = SqlIdentifier.QuotePart(c);
                    return $"t.{quoted} = s.{quoted}";
                }));
                var joinClause = JoinKeys(keyColumns);
                var sql = $"UPDATE t SET {setClause} FROM {quotedTable} AS t INNER JOIN {quotedTemp} AS s ON {joinClause};";
                return await lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease.Transaction, cancellationToken))
                    .ConfigureAwait(false);
            }
            finally
            {
                await DropTempTableAsync(lease, quotedTemp).ConfigureAwait(false);
            }
        });

    /// <inheritdoc />
    public Task<int> BulkMergeAsync<T>(
        string tableName,
        IEnumerable<T> items,
        string[] keyColumns,
        string[] updateColumns,
        int batchSize = 5000,
        CancellationToken cancellationToken = default)
        => ExecuteScopedAsync("BulkMerge", cancellationToken, async lease =>
        {
            ArgumentNullException.ThrowIfNull(items);
            ValidateKeysAndUpdates(keyColumns, updateColumns);
            var allMap = TypeColumnMap.For<T>(columns: null);
            foreach (var key in keyColumns.Concat(updateColumns))
            {
                _ = allMap.IndexOf(key);
            }

            var quotedTable = SqlIdentifier.Quote(tableName);
            var tempName = NewTempTableName();
            var quotedTemp = SqlIdentifier.QuoteTempTable(tempName);

            await CreateTempTableAsync(lease, quotedTemp, allMap, keyColumns, cancellationToken).ConfigureAwait(false);
            try
            {
                var copied = await WriteBulkChunkedAsync(lease, quotedTemp, items, allMap, batchSize, cancellationToken)
                    .ConfigureAwait(false);
                if (copied == 0)
                {
                    return 0;
                }

                var onClause = JoinKeys(keyColumns);
                var updateSet = string.Join(", ", updateColumns.Select(c =>
                {
                    var quoted = SqlIdentifier.QuotePart(c);
                    return $"t.{quoted} = s.{quoted}";
                }));
                var insertCols = string.Join(", ", allMap.ColumnNames.Select(SqlIdentifier.QuotePart));
                var insertVals = string.Join(", ", allMap.ColumnNames.Select(c => "s." + SqlIdentifier.QuotePart(c)));
                var sql =
                    $"MERGE {quotedTable} WITH (HOLDLOCK) AS t " +
                    $"USING {quotedTemp} AS s ON {onClause} " +
                    $"WHEN MATCHED THEN UPDATE SET {updateSet} " +
                    $"WHEN NOT MATCHED THEN INSERT ({insertCols}) VALUES ({insertVals});";

                return await lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease.Transaction, cancellationToken))
                    .ConfigureAwait(false);
            }
            finally
            {
                await DropTempTableAsync(lease, quotedTemp).ConfigureAwait(false);
            }
        });

    /// <inheritdoc />
    public Task<int> BulkDeleteAsync<TKey>(
        string tableName,
        string keyColumn,
        IEnumerable<TKey> ids,
        int chunkSize = 1000,
        CancellationToken cancellationToken = default)
        => ExecuteScopedAsync("BulkDelete", cancellationToken, async lease =>
        {
            ArgumentNullException.ThrowIfNull(ids);
            if (chunkSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(chunkSize));
            }

            var quotedTable = SqlIdentifier.Quote(tableName);
            var quotedKey = SqlIdentifier.QuotePart(keyColumn);

            if (ids is ICollection<TKey> counted && counted.Count > 2000)
            {
                var list = ids as IList<TKey> ?? counted.ToList();
                return await BulkDeleteViaTempTableAsync(lease, quotedTable, keyColumn, quotedKey, list, cancellationToken)
                    .ConfigureAwait(false);
            }

            var buffered = ids as IList<TKey> ?? ids.ToList();
            if (buffered.Count == 0)
            {
                return 0;
            }

            if (buffered.Count > 2000)
            {
                return await BulkDeleteViaTempTableAsync(lease, quotedTable, keyColumn, quotedKey, buffered, cancellationToken)
                    .ConfigureAwait(false);
            }

            var affected = 0;
            var safeChunk = Math.Min(chunkSize, 2000);
            for (var offset = 0; offset < buffered.Count; offset += safeChunk)
            {
                var take = Math.Min(safeChunk, buffered.Count - offset);
                var chunk = new TKey[take];
                for (var i = 0; i < take; i++)
                {
                    chunk[i] = buffered[offset + i];
                }

                var sql = $"DELETE FROM {quotedTable} WHERE {quotedKey} IN @Ids;";
                affected += await lease.Connection.ExecuteAsync(
                        CreateCommand(sql, new { Ids = chunk }, lease.Transaction, cancellationToken))
                    .ConfigureAwait(false);
            }

            return affected;
        });

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await ClearTransactionAsync(commit: false, CancellationToken.None).ConfigureAwait(false);
        Interlocked.Exchange(ref _busy, 0);
        Interlocked.Exchange(ref _txOp, 0);
    }

    private async Task<int> BulkDeleteViaTempTableAsync<TKey>(
        ConnectionLease lease,
        string quotedTable,
        string keyColumn,
        string quotedKey,
        IList<TKey> ids,
        CancellationToken cancellationToken)
    {
        var tempName = NewTempTableName();
        var quotedTemp = SqlIdentifier.QuoteTempTable(tempName);
        var keyType = SqlClrTypeMap.ToSqlType(typeof(TKey), forKey: true);
        var createSql = $"CREATE TABLE {quotedTemp} ({quotedKey} {keyType} NOT NULL PRIMARY KEY);";
        await lease.Connection.ExecuteAsync(CreateCommand(createSql, null, lease.Transaction, cancellationToken))
            .ConfigureAwait(false);
        try
        {
            var map = TypeColumnMap.For<KeyRow<TKey>>(["Key"]);
            var rows = new KeyRow<TKey>[ids.Count];
            for (var i = 0; i < ids.Count; i++)
            {
                rows[i] = new KeyRow<TKey> { Key = ids[i] };
            }

            await WriteBulkChunkedAsync(
                    lease,
                    quotedTemp,
                    rows,
                    map,
                    batchSize: 5000,
                    cancellationToken,
                    destinationColumnOverrides: [keyColumn])
                .ConfigureAwait(false);

            var sql = $"DELETE t FROM {quotedTable} AS t INNER JOIN {quotedTemp} AS s ON t.{quotedKey} = s.{quotedKey};";
            return await lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease.Transaction, cancellationToken))
                .ConfigureAwait(false);
        }
        finally
        {
            await DropTempTableAsync(lease, quotedTemp).ConfigureAwait(false);
        }
    }

    private async Task<int> WriteBulkChunkedAsync<T>(
        ConnectionLease lease,
        string destinationTable,
        IEnumerable<T> items,
        TypeColumnMap<T> map,
        int batchSize,
        CancellationToken cancellationToken,
        string[]? destinationColumnOverrides = null)
    {
        if (batchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(batchSize));
        }

        var chunkSize = Math.Max(1, _options.BulkChunkSize);
        var copied = 0;
        var ownTx = lease.Transaction is null;
        DbTransaction? localTx = null;
        if (ownTx)
        {
            localTx = await lease.Connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        }

        var transaction = lease.Transaction ?? localTx;
        try
        {
            if (items is IList<T> list)
            {
                for (var offset = 0; offset < list.Count; offset += chunkSize)
                {
                    var take = Math.Min(chunkSize, list.Count - offset);
                    var window = new T[take];
                    for (var i = 0; i < take; i++)
                    {
                        window[i] = list[offset + i];
                    }

                    await WriteBulkAsync(lease, destinationTable, window, map, batchSize, transaction, cancellationToken, destinationColumnOverrides)
                        .ConfigureAwait(false);
                    copied += take;
                }
            }
            else
            {
                var window = new List<T>(chunkSize);
                foreach (var item in items)
                {
                    window.Add(item);
                    if (window.Count >= chunkSize)
                    {
                        await WriteBulkAsync(lease, destinationTable, window, map, batchSize, transaction, cancellationToken, destinationColumnOverrides)
                            .ConfigureAwait(false);
                        copied += window.Count;
                        window.Clear();
                    }
                }

                if (window.Count > 0)
                {
                    await WriteBulkAsync(lease, destinationTable, window, map, batchSize, transaction, cancellationToken, destinationColumnOverrides)
                        .ConfigureAwait(false);
                    copied += window.Count;
                }
            }

            if (localTx is not null)
            {
                await localTx.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            return copied;
        }
        catch
        {
            if (localTx is not null)
            {
                await localTx.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
        finally
        {
            if (localTx is not null)
            {
                await localTx.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async Task WriteBulkAsync<T>(
        ConnectionLease lease,
        string destinationTable,
        IReadOnlyList<T> items,
        TypeColumnMap<T> map,
        int batchSize,
        IDbTransaction? transaction,
        CancellationToken cancellationToken,
        string[]? destinationColumnOverrides)
    {
        if (items.Count == 0)
        {
            return;
        }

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
            BatchSize = batchSize,
            EnableStreaming = true,
            BulkCopyTimeout = Math.Max(1, _options.CommandTimeoutSeconds)
        };

        for (var i = 0; i < map.ColumnNames.Length; i++)
        {
            bulk.ColumnMappings.Add(map.ColumnNames[i], destinationColumns[i]);
        }

        await bulk.WriteToServerAsync(reader, cancellationToken).ConfigureAwait(false);
    }

    private async Task CreateTempTableAsync<T>(
        ConnectionLease lease,
        string quotedTemp,
        TypeColumnMap<T> map,
        string[] keyColumns,
        CancellationToken cancellationToken)
    {
        await CreateTempTableAsync(lease, quotedTemp, map.ColumnNames, map.FieldTypes, keyColumns, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task CreateTempTableAsync(
        ConnectionLease lease,
        string quotedTemp,
        string[] columnNames,
        Type[] fieldTypes,
        string[] keyColumns,
        CancellationToken cancellationToken)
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
        await lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease.Transaction, cancellationToken))
            .ConfigureAwait(false);

        var indexCols = string.Join(", ", keyColumns.Select(SqlIdentifier.QuotePart));
        var indexSql = $"CREATE UNIQUE CLUSTERED INDEX [IX_TempKeys] ON {quotedTemp} ({indexCols});";
        await lease.Connection.ExecuteAsync(CreateCommand(indexSql, null, lease.Transaction, cancellationToken))
            .ConfigureAwait(false);
    }

    private async Task DropTempTableAsync(ConnectionLease lease, string quotedTemp)
    {
        try
        {
            var sql = $"DROP TABLE IF EXISTS {quotedTemp};";
            await lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease.Transaction, CancellationToken.None))
                .ConfigureAwait(false);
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
        CancellationToken cancellationToken,
        Func<ConnectionLease, Task<T>> action)
    {
        using var op = Enter();
        var lease = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await TrackAsync(operation, () => action(lease)).ConfigureAwait(false);
        }
        finally
        {
            await lease.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task<ConnectionLease> AcquireAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        if (_connection is not null)
        {
            return new ConnectionLease(_connection, _transaction, ownsConnection: false);
        }

        var connection = await _connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        return new ConnectionLease(connection, transaction: null, ownsConnection: true);
    }

    private CommandDefinition CreateCommand(
        string sql,
        object? param,
        IDbTransaction? transaction,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            throw new ArgumentException("SQL is required.", nameof(sql));
        }

        var timeout = Math.Max(1, _options.CommandTimeoutSeconds);
        return new CommandDefinition(
            sql,
            param,
            transaction,
            commandTimeout: timeout,
            cancellationToken: cancellationToken);
    }

    private async Task<T> TrackAsync<T>(string operation, Func<Task<T>> action)
    {
        var start = Stopwatch.GetTimestamp();
        using var activity = ActivitySource.StartActivity(operation);
        activity?.SetTag("tenant.id", _tenantContext.TenantId);
        activity?.SetTag("db.system", "microsoft.sql_server");
        try
        {
            return await action().ConfigureAwait(false);
        }
        finally
        {
            var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            activity?.SetTag("db.elapsed_ms", elapsedMs);
            var traceId = Activity.Current?.TraceId.ToString();
            if (elapsedMs >= _options.SlowQueryMs)
            {
                _logger.LogWarning(
                    "Slow SQL {Operation} {SqlElapsedMs} TenantId={TenantId} TraceId={TraceId}",
                    operation,
                    elapsedMs,
                    _tenantContext.TenantId,
                    traceId);
            }
            else
            {
                _logger.LogDebug(
                    "SQL {Operation} {SqlElapsedMs} TenantId={TenantId} TraceId={TraceId}",
                    operation,
                    elapsedMs,
                    _tenantContext.TenantId,
                    traceId);
            }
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

    private static string JoinKeys(string[] keyColumns) =>
        string.Join(" AND ", keyColumns.Select(c =>
        {
            var quoted = SqlIdentifier.QuotePart(c);
            return $"t.{quoted} = s.{quoted}";
        }));

    private static string NewTempTableName() => "#Temp_" + Guid.NewGuid().ToString("N");

    private async Task ClearTransactionAsync(bool commit, CancellationToken cancellationToken)
    {
        if (_transaction is not null)
        {
            try
            {
                if (commit)
                {
                    await _transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await _transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                await _transaction.DisposeAsync().ConfigureAwait(false);
                _transaction = null;
            }
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
            _connection = null;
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

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            if (_completed)
            {
                return;
            }

            await _owner.ClearTransactionAsync(commit: true, cancellationToken).ConfigureAwait(false);
            _completed = true;
            Interlocked.Exchange(ref _owner._busy, 0);
        }

        public async Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            if (_completed)
            {
                return;
            }

            await _owner.ClearTransactionAsync(commit: false, cancellationToken).ConfigureAwait(false);
            _completed = true;
            Interlocked.Exchange(ref _owner._busy, 0);
        }

        public async ValueTask DisposeAsync()
        {
            if (!_completed)
            {
                await RollbackAsync().ConfigureAwait(false);
            }
        }
    }

    private readonly struct ConnectionLease : IAsyncDisposable
    {
        public ConnectionLease(DbConnection connection, DbTransaction? transaction, bool ownsConnection)
        {
            Connection = connection;
            Transaction = transaction;
            OwnsConnection = ownsConnection;
        }

        public DbConnection Connection { get; }

        public DbTransaction? Transaction { get; }

        public bool OwnsConnection { get; }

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

    private sealed class KeyRow<TKey>
    {
        public TKey Key { get; set; } = default!;
    }
}

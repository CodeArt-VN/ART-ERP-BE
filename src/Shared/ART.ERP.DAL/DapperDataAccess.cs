using System.Data;
using System.Data.Common;
using Dapper;
using Microsoft.Data.SqlClient;

namespace ART.ERP.DAL;

/// <summary>
/// Dapper-backed <see cref="IDataAccess"/> with tenant connections, ambient transactions, and SQL Server bulk helpers.
/// </summary>
public sealed class DapperDataAccess : IDataAccess
{
    private readonly IDbConnectionFactory _connectionFactory;
    private DbConnection? _connection;
    private DbTransaction? _transaction;
    private bool _disposed;

    public DapperDataAccess(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<T>> QueryAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default)
    {
        var lease = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var rows = await lease.Connection.QueryAsync<T>(CreateCommand(sql, param, lease.Transaction, cancellationToken))
                .ConfigureAwait(false);
            return rows.AsList();
        }
        finally
        {
            await lease.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<T?> QueryFirstOrDefaultAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default)
    {
        var lease = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await lease.Connection.QueryFirstOrDefaultAsync<T>(
                    CreateCommand(sql, param, lease.Transaction, cancellationToken))
                .ConfigureAwait(false);
        }
        finally
        {
            await lease.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<int> ExecuteAsync(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default)
    {
        var lease = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await lease.Connection.ExecuteAsync(CreateCommand(sql, param, lease.Transaction, cancellationToken))
                .ConfigureAwait(false);
        }
        finally
        {
            await lease.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<T?> ExecuteScalarAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default)
    {
        var lease = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await lease.Connection.ExecuteScalarAsync<T>(
                    CreateCommand(sql, param, lease.Transaction, cancellationToken))
                .ConfigureAwait(false);
        }
        finally
        {
            await lease.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<IDalTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_transaction is not null)
        {
            throw new InvalidOperationException("A transaction is already active on this data access scope.");
        }

        _connection = await _connectionFactory.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        _transaction = await _connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        return new DalTransaction(this);
    }

    /// <inheritdoc />
    public async Task<int> BulkInsertAsync<T>(
        string tableName,
        IEnumerable<T> items,
        int batchSize = 5000,
        string[]? columns = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        var list = items as IList<T> ?? items.ToList();
        if (list.Count == 0)
        {
            return 0;
        }

        var map = TypeColumnMap.For(typeof(T), columns);
        var quotedTable = SqlIdentifier.Quote(tableName);
        var lease = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await WriteBulkAsync(lease, quotedTable, list, map, batchSize, cancellationToken).ConfigureAwait(false);
            return list.Count;
        }
        finally
        {
            await lease.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<int> BulkUpdateAsync<T>(
        string tableName,
        IEnumerable<T> items,
        string[] keyColumns,
        string[] updateColumns,
        int batchSize = 5000,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        ValidateKeysAndUpdates(keyColumns, updateColumns);
        var list = items as IList<T> ?? items.ToList();
        if (list.Count == 0)
        {
            return 0;
        }

        var columns = DistinctColumns(keyColumns, updateColumns);
        var map = TypeColumnMap.For(typeof(T), columns);
        var quotedTable = SqlIdentifier.Quote(tableName);
        var tempName = NewTempTableName();
        var quotedTemp = SqlIdentifier.QuoteTempTable(tempName);

        var lease = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await CreateTempTableAsync(lease, quotedTemp, map, cancellationToken).ConfigureAwait(false);
            try
            {
                await WriteBulkAsync(lease, quotedTemp, list, map, batchSize, cancellationToken).ConfigureAwait(false);
                var setClause = string.Join(", ", updateColumns.Select(c =>
                {
                    var quoted = SqlIdentifier.QuotePart(c);
                    return $"t.{quoted} = s.{quoted}";
                }));
                var joinClause = string.Join(" AND ", keyColumns.Select(c =>
                {
                    var quoted = SqlIdentifier.QuotePart(c);
                    return $"t.{quoted} = s.{quoted}";
                }));
                var sql = $"UPDATE t SET {setClause} FROM {quotedTable} AS t INNER JOIN {quotedTemp} AS s ON {joinClause};";
                return await lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease.Transaction, cancellationToken))
                    .ConfigureAwait(false);
            }
            finally
            {
                await DropTempTableAsync(lease, quotedTemp, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            await lease.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<int> BulkMergeAsync<T>(
        string tableName,
        IEnumerable<T> items,
        string[] keyColumns,
        string[] updateColumns,
        int batchSize = 5000,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        ValidateKeysAndUpdates(keyColumns, updateColumns);
        var list = items as IList<T> ?? items.ToList();
        if (list.Count == 0)
        {
            return 0;
        }

        var allMap = TypeColumnMap.For(typeof(T), columns: null);
        foreach (var key in keyColumns.Concat(updateColumns))
        {
            _ = allMap.IndexOf(key);
        }

        var quotedTable = SqlIdentifier.Quote(tableName);
        var tempName = NewTempTableName();
        var quotedTemp = SqlIdentifier.QuoteTempTable(tempName);

        var lease = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await CreateTempTableAsync(lease, quotedTemp, allMap, cancellationToken).ConfigureAwait(false);
            try
            {
                await WriteBulkAsync(lease, quotedTemp, list, allMap, batchSize, cancellationToken).ConfigureAwait(false);

                var onClause = string.Join(" AND ", keyColumns.Select(c =>
                {
                    var quoted = SqlIdentifier.QuotePart(c);
                    return $"t.{quoted} = s.{quoted}";
                }));
                var updateSet = string.Join(", ", updateColumns.Select(c =>
                {
                    var quoted = SqlIdentifier.QuotePart(c);
                    return $"t.{quoted} = s.{quoted}";
                }));
                var insertCols = string.Join(", ", allMap.ColumnNames.Select(SqlIdentifier.QuotePart));
                var insertVals = string.Join(", ", allMap.ColumnNames.Select(c => "s." + SqlIdentifier.QuotePart(c)));
                var sql =
                    $"MERGE {quotedTable} AS t " +
                    $"USING {quotedTemp} AS s ON {onClause} " +
                    $"WHEN MATCHED THEN UPDATE SET {updateSet} " +
                    $"WHEN NOT MATCHED THEN INSERT ({insertCols}) VALUES ({insertVals});";

                return await lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease.Transaction, cancellationToken))
                    .ConfigureAwait(false);
            }
            finally
            {
                await DropTempTableAsync(lease, quotedTemp, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            await lease.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<int> BulkDeleteAsync<TKey>(
        string tableName,
        string keyColumn,
        IEnumerable<TKey> ids,
        int chunkSize = 1000,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (chunkSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkSize));
        }

        var list = ids as IList<TKey> ?? ids.ToList();
        if (list.Count == 0)
        {
            return 0;
        }

        var quotedTable = SqlIdentifier.Quote(tableName);
        var quotedKey = SqlIdentifier.QuotePart(keyColumn);
        var lease = await AcquireAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (list.Count > 2000)
            {
                return await BulkDeleteViaTempTableAsync(lease, quotedTable, keyColumn, quotedKey, list, cancellationToken)
                    .ConfigureAwait(false);
            }

            var affected = 0;
            var safeChunk = Math.Min(chunkSize, 2000);
            for (var offset = 0; offset < list.Count; offset += safeChunk)
            {
                var chunk = list.Skip(offset).Take(safeChunk).ToArray();
                var sql = $"DELETE FROM {quotedTable} WHERE {quotedKey} IN @Ids;";
                affected += await lease.Connection.ExecuteAsync(
                        CreateCommand(sql, new { Ids = chunk }, lease.Transaction, cancellationToken))
                    .ConfigureAwait(false);
            }

            return affected;
        }
        finally
        {
            await lease.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await ClearTransactionAsync(commit: false).ConfigureAwait(false);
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
        var keyType = SqlClrTypeMap.ToSqlType(typeof(TKey));
        var createSql = $"CREATE TABLE {quotedTemp} ({quotedKey} {keyType} NOT NULL);";
        await lease.Connection.ExecuteAsync(CreateCommand(createSql, null, lease.Transaction, cancellationToken))
            .ConfigureAwait(false);
        try
        {
            var rows = ids.Select(id => new KeyRow<TKey> { Key = id }).ToList();
            var map = TypeColumnMap.For(typeof(KeyRow<TKey>), ["Key"]);
            await WriteBulkAsync(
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
            await DropTempTableAsync(lease, quotedTemp, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task WriteBulkAsync<T>(
        ConnectionLease lease,
        string destinationTable,
        IList<T> items,
        TypeColumnMap map,
        int batchSize,
        CancellationToken cancellationToken,
        string[]? destinationColumnOverrides = null)
    {
        if (lease.Connection is not SqlConnection sqlConnection)
        {
            throw new NotSupportedException("Bulk operations currently require SQL Server.");
        }

        if (batchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(batchSize));
        }

        var destinationColumns = destinationColumnOverrides ?? map.ColumnNames;
        using var reader = new ObjectDataReader<T>(items, map.ColumnNames);
        using var bulk = new SqlBulkCopy(
            sqlConnection,
            SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.KeepNulls,
            lease.Transaction as SqlTransaction)
        {
            DestinationTableName = destinationTable,
            BatchSize = batchSize,
            EnableStreaming = true
        };

        for (var i = 0; i < map.ColumnNames.Length; i++)
        {
            bulk.ColumnMappings.Add(map.ColumnNames[i], destinationColumns[i]);
        }

        await bulk.WriteToServerAsync(reader, cancellationToken).ConfigureAwait(false);
    }

    private static async Task CreateTempTableAsync(
        ConnectionLease lease,
        string quotedTemp,
        TypeColumnMap map,
        CancellationToken cancellationToken)
    {
        var columns = new string[map.ColumnNames.Length];
        for (var i = 0; i < map.ColumnNames.Length; i++)
        {
            var sqlType = SqlClrTypeMap.ToSqlType(map.FieldTypes[i]);
            columns[i] = $"{SqlIdentifier.QuotePart(map.ColumnNames[i])} {sqlType} NULL";
        }

        var sql = $"CREATE TABLE {quotedTemp} ({string.Join(", ", columns)});";
        await lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease.Transaction, cancellationToken))
            .ConfigureAwait(false);
    }

    private static Task DropTempTableAsync(ConnectionLease lease, string quotedTemp, CancellationToken cancellationToken)
    {
        var sql = $"DROP TABLE IF EXISTS {quotedTemp};";
        return lease.Connection.ExecuteAsync(CreateCommand(sql, null, lease.Transaction, cancellationToken));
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

    private static CommandDefinition CreateCommand(
        string sql,
        object? param,
        IDbTransaction? transaction,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            throw new ArgumentException("SQL is required.", nameof(sql));
        }

        return new CommandDefinition(sql, param, transaction, cancellationToken: cancellationToken);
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

    private static string NewTempTableName() => "#Temp_" + Guid.NewGuid().ToString("N");

    private async Task ClearTransactionAsync(bool commit)
    {
        if (_transaction is not null)
        {
            try
            {
                if (commit)
                {
                    await _transaction.CommitAsync().ConfigureAwait(false);
                }
                else
                {
                    await _transaction.RollbackAsync().ConfigureAwait(false);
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

            _completed = true;
            await _owner.ClearTransactionAsync(commit: true).ConfigureAwait(false);
        }

        public async Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            if (_completed)
            {
                return;
            }

            _completed = true;
            await _owner.ClearTransactionAsync(commit: false).ConfigureAwait(false);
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

    private sealed class KeyRow<TKey>
    {
        public TKey Key { get; set; } = default!;
    }
}

namespace CA.DAL;

/// <summary>
/// Data access entry point. All database queries go through DAL; no DbContext/EF.
/// When <c>cancellationToken</c> is omitted, the current HTTP request's abort token is used.
/// When <c>commandTimeout</c> is omitted, the configured default for the operation kind is used.
/// </summary>
public interface IDataAccess : IAsyncDisposable
{
    /// <summary>Tenant id of the current scope.</summary>
    string TenantId { get; }

    /// <summary>DAL options of the current scope.</summary>
    DalOptions Options { get; }

    /// <summary>Runs a query and maps every row to <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="sql">SQL text.</param>
    /// <param name="param">Parameters.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <param name="commandTimeout">Timeout in seconds.</param>
    /// <param name="role">Database role. Defaults to <see cref="ITenantContext.DbRole"/>.</param>
    /// <returns>The mapped rows.</returns>
    Task<IReadOnlyList<T>> QueryAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null,
        DbRole? role = null);

    /// <summary>Runs a query and returns the first row, or default when none.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="sql">SQL text.</param>
    /// <param name="param">Parameters.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <param name="commandTimeout">Timeout in seconds.</param>
    /// <param name="role">Database role. Defaults to <see cref="ITenantContext.DbRole"/>.</param>
    /// <returns>The first row or default.</returns>
    Task<T?> QueryFirstOrDefaultAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null,
        DbRole? role = null);

    /// <summary>
    /// Read-through cached query. The key is prefixed with the current tenant id.
    /// Treat the returned rows as immutable. Bypasses the cache inside a transaction.
    /// </summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="cacheKey">Tenant-local key, for example <c>item:active</c>.</param>
    /// <param name="sql">SQL text.</param>
    /// <param name="param">Parameters.</param>
    /// <param name="ttl">Lifetime. Defaults to <see cref="DalOptions.QueryCacheSeconds"/>.</param>
    /// <param name="role">Database role. Defaults to <see cref="ITenantContext.DbRole"/>.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <param name="commandTimeout">Timeout in seconds.</param>
    /// <returns>The cached or freshly loaded rows.</returns>
    Task<IReadOnlyList<T>> QueryCachedAsync<T>(
        string cacheKey,
        string sql,
        object? param = null,
        TimeSpan? ttl = null,
        DbRole? role = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null);

    /// <summary>
    /// Read-through cached single-row query. The key is prefixed with the current tenant id.
    /// Treat the returned row as immutable. Bypasses the cache inside a transaction.
    /// </summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="cacheKey">Tenant-local key, for example <c>config:tenant</c>.</param>
    /// <param name="sql">SQL text.</param>
    /// <param name="param">Parameters.</param>
    /// <param name="ttl">Lifetime. Defaults to <see cref="DalOptions.QueryCacheSeconds"/>.</param>
    /// <param name="role">Database role. Defaults to <see cref="ITenantContext.DbRole"/>.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <param name="commandTimeout">Timeout in seconds.</param>
    /// <returns>The cached or freshly loaded row.</returns>
    Task<T?> QueryFirstOrDefaultCachedAsync<T>(
        string cacheKey,
        string sql,
        object? param = null,
        TimeSpan? ttl = null,
        DbRole? role = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null);

    /// <summary>Removes one cached entry of the current tenant. Inside a transaction it runs after commit.</summary>
    /// <param name="cacheKey">Tenant-local key.</param>
    void InvalidateCache(string cacheKey);

    /// <summary>
    /// Removes cached entries of the current tenant whose key starts with <paramref name="prefix"/>.
    /// An empty prefix clears the whole tenant. Inside a transaction it runs after commit.
    /// </summary>
    /// <param name="prefix">Tenant-local key prefix, for example <c>item:</c>.</param>
    void InvalidateCachePrefix(string prefix);

    /// <summary>Executes a non-query command on the primary and returns the affected row count.</summary>
    /// <param name="sql">SQL text.</param>
    /// <param name="param">Parameters.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <param name="commandTimeout">Timeout in seconds.</param>
    /// <returns>Affected rows.</returns>
    Task<int> ExecuteAsync(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null);

    /// <summary>Executes a scalar command. Defaults to the primary because it is often used for writes.</summary>
    /// <typeparam name="T">Scalar type.</typeparam>
    /// <param name="sql">SQL text.</param>
    /// <param name="param">Parameters.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <param name="commandTimeout">Timeout in seconds.</param>
    /// <param name="role">Database role. Defaults to <see cref="DbRole.Primary"/>.</param>
    /// <returns>The scalar value.</returns>
    Task<T?> ExecuteScalarAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null,
        DbRole? role = null);

    /// <summary>Begins a transaction on a primary connection kept open for this scope.</summary>
    /// <param name="cancellationToken">Cancels opening the transaction.</param>
    /// <returns>The transaction. Dispose it promptly to release the connection.</returns>
    Task<IDalTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Bulk-inserts <paramref name="items"/> into <paramref name="tableName"/> with a streaming <c>SqlBulkCopy</c>.
    /// </summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="tableName">Destination table.</param>
    /// <param name="items">Rows to insert.</param>
    /// <param name="batchSize">Rows per bulk batch.</param>
    /// <param name="columns">Columns to copy. Null copies every mapped column.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <param name="commandTimeout">Timeout in seconds.</param>
    /// <returns>Inserted rows.</returns>
    Task<int> BulkInsertAsync<T>(
        string tableName,
        IEnumerable<T> items,
        int batchSize = 5000,
        string[]? columns = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null);

    /// <summary>
    /// Bulk-updates rows by copying <paramref name="items"/> into a temp table, then one <c>UPDATE ... FROM</c>.
    /// </summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="tableName">Destination table.</param>
    /// <param name="items">Rows to update.</param>
    /// <param name="keyColumns">Columns that identify a row.</param>
    /// <param name="updateColumns">Columns to overwrite.</param>
    /// <param name="batchSize">Rows per bulk batch.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <param name="commandTimeout">Timeout in seconds.</param>
    /// <returns>Updated rows.</returns>
    Task<int> BulkUpdateAsync<T>(
        string tableName,
        IEnumerable<T> items,
        string[] keyColumns,
        string[] updateColumns,
        int batchSize = 5000,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null);

    /// <summary>
    /// Bulk upsert: temp table + <c>MERGE</c> (update when matched, insert when not).
    /// </summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="tableName">Destination table.</param>
    /// <param name="items">Rows to merge.</param>
    /// <param name="keyColumns">Columns that identify a row.</param>
    /// <param name="updateColumns">Columns to overwrite on match.</param>
    /// <param name="batchSize">Rows per bulk batch.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <param name="commandTimeout">Timeout in seconds.</param>
    /// <returns>Affected rows.</returns>
    Task<int> BulkMergeAsync<T>(
        string tableName,
        IEnumerable<T> items,
        string[] keyColumns,
        string[] updateColumns,
        int batchSize = 5000,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null);

    /// <summary>
    /// Bulk-deletes by key: streams <paramref name="ids"/> into a temp table, then one <c>DELETE ... FROM</c>.
    /// </summary>
    /// <typeparam name="TKey">Key type.</typeparam>
    /// <param name="tableName">Destination table.</param>
    /// <param name="keyColumn">Key column.</param>
    /// <param name="ids">Keys to delete.</param>
    /// <param name="chunkSize">Keys per bulk batch.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <param name="commandTimeout">Timeout in seconds.</param>
    /// <returns>Deleted rows.</returns>
    Task<int> BulkDeleteAsync<TKey>(
        string tableName,
        string keyColumn,
        IEnumerable<TKey> ids,
        int chunkSize = 1000,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null);
}

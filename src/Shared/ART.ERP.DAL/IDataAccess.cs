namespace ART.ERP.DAL;

/// <summary>
/// Data access entry point. All database queries go through DAL; no DbContext/EF.
/// </summary>
public interface IDataAccess : IAsyncDisposable
{
    /// <summary>Runs a query and maps every row to <typeparamref name="T"/>.</summary>
    Task<IReadOnlyList<T>> QueryAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default);

    /// <summary>Runs a query and returns the first row, or default when none.</summary>
    Task<T?> QueryFirstOrDefaultAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default);

    /// <summary>Executes a non-query command and returns the affected row count.</summary>
    Task<int> ExecuteAsync(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default);

    /// <summary>Executes a scalar command.</summary>
    Task<T?> ExecuteScalarAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default);

    /// <summary>Begins a transaction on a connection kept open for this scope.</summary>
    Task<IDalTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Bulk-inserts <paramref name="items"/> into <paramref name="tableName"/> with <c>SqlBulkCopy</c>.
    /// </summary>
    Task<int> BulkInsertAsync<T>(
        string tableName,
        IEnumerable<T> items,
        int batchSize = 5000,
        string[]? columns = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Bulk-updates rows by copying <paramref name="items"/> into a temp table, then one <c>UPDATE ... FROM</c>.
    /// </summary>
    Task<int> BulkUpdateAsync<T>(
        string tableName,
        IEnumerable<T> items,
        string[] keyColumns,
        string[] updateColumns,
        int batchSize = 5000,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Bulk upsert: temp table + <c>MERGE</c> (update when matched, insert when not).
    /// </summary>
    Task<int> BulkMergeAsync<T>(
        string tableName,
        IEnumerable<T> items,
        string[] keyColumns,
        string[] updateColumns,
        int batchSize = 5000,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Bulk-deletes by key. Chunks at <paramref name="chunkSize"/>; uses a temp table when the id count exceeds 2000.
    /// </summary>
    Task<int> BulkDeleteAsync<TKey>(
        string tableName,
        string keyColumn,
        IEnumerable<TKey> ids,
        int chunkSize = 1000,
        CancellationToken cancellationToken = default);
}

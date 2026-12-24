namespace ART.ERP.DAL;

/// <summary>
/// Data access entry point. All database queries go through DAL; no DbContext/EF.
/// </summary>
public interface IDataAccess
{
    Task<IReadOnlyList<T>> QueryAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default) where T : class, new();

    Task<T?> QueryFirstOrDefaultAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default) where T : class, new();

    Task<int> ExecuteAsync(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default);

    Task<T?> ExecuteScalarAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default);
}

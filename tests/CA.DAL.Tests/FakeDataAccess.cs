using Dapper;

namespace CA.DAL.Tests;

internal sealed class FakeDataAccess : IDataAccess
{
    public List<(string Sql, Dictionary<string, object?> Params, DbRole? Role)> Calls { get; } = [];
    public object? Row { get; set; }

    public string Sql => Calls[^1].Sql;
    public IEnumerable<object?> Values => Calls[^1].Params.Values;

    public string TenantId => "7";
    public DalOptions Options { get; } = new();

    private void Record(string sql, object? param, DbRole? role = null)
    {
        var values = new Dictionary<string, object?>();
        if (param is DynamicParameters dp)
        {
            foreach (var name in dp.ParameterNames) values[name] = dp.Get<object?>(name);
        }

        Calls.Add((sql, values, role));
    }

    public Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default, int? commandTimeout = null, DbRole? role = null)
    {
        Record(sql, param, role);
        return Task.FromResult<IReadOnlyList<T>>(Row is T row ? [row] : []);
    }

    public Task<T?> QueryFirstOrDefaultAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default, int? commandTimeout = null, DbRole? role = null)
    {
        Record(sql, param, role);
        return Task.FromResult(Row is T row ? row : default);
    }

    public Task<int> ExecuteAsync(string sql, object? param = null, CancellationToken cancellationToken = default, int? commandTimeout = null)
    {
        Record(sql, param);
        return Task.FromResult(1);
    }

    public Task<T?> ExecuteScalarAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default, int? commandTimeout = null, DbRole? role = null)
    {
        Record(sql, param, role);
        return Task.FromResult((T?)(object)1);
    }

    public Task<IReadOnlyList<T>> QueryCachedAsync<T>(string cacheKey, string sql, object? param = null, TimeSpan? ttl = null, DbRole? role = null, CancellationToken cancellationToken = default, int? commandTimeout = null) => throw new NotSupportedException();
    public Task<T?> QueryFirstOrDefaultCachedAsync<T>(string cacheKey, string sql, object? param = null, TimeSpan? ttl = null, DbRole? role = null, CancellationToken cancellationToken = default, int? commandTimeout = null) => throw new NotSupportedException();
    public void InvalidateCache(string cacheKey) { }
    public void InvalidateCachePrefix(string prefix) { }
    public Task<IDalTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<int> BulkInsertAsync<T>(string tableName, IEnumerable<T> items, int batchSize = 5000, string[]? columns = null, CancellationToken cancellationToken = default, int? commandTimeout = null) => throw new NotSupportedException();
    public Task<int> BulkUpdateAsync<T>(string tableName, IEnumerable<T> items, string[] keyColumns, string[] updateColumns, int batchSize = 5000, CancellationToken cancellationToken = default, int? commandTimeout = null) => throw new NotSupportedException();
    public Task<int> BulkMergeAsync<T>(string tableName, IEnumerable<T> items, string[] keyColumns, string[] updateColumns, int batchSize = 5000, CancellationToken cancellationToken = default, int? commandTimeout = null) => throw new NotSupportedException();
    public Task<int> BulkDeleteAsync<TKey>(string tableName, string keyColumn, IEnumerable<TKey> ids, int chunkSize = 1000, CancellationToken cancellationToken = default, int? commandTimeout = null) => throw new NotSupportedException();
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

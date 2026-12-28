using System.Text.Json;

namespace CA.DAL;

/// <summary>Generic CRUD operations for DTOs marked with <c>[Table]</c>.</summary>
public static class CrudExtensions
{
    /// <summary>Lists rows matching <paramref name="query"/>.</summary>
    /// <typeparam name="T">DTO type.</typeparam>
    /// <param name="db">Data access.</param>
    /// <param name="query">Query definition.</param>
    /// <param name="scope">Mandatory row filter.</param>
    /// <param name="allowDeleted">Whether the query may include deleted rows.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching rows.</returns>
    public static Task<IReadOnlyList<T>> ListAsync<T>(
        this IDataAccess db,
        QueryRequest query,
        CrudScope? scope = null,
        bool allowDeleted = false,
        CancellationToken cancellationToken = default) where T : class, new()
    {
        var builder = new QueryBuilder<T>(db.TenantId, db.Options, scope, allowDeleted);
        var sql = builder.BuildList(query);
        return db.QueryAsync<T>(sql, builder.Parameters, cancellationToken);
    }

    /// <summary>Selects some fields of every row matching <paramref name="query"/>, without sorting or paging.</summary>
    /// <typeparam name="T">DTO type.</typeparam>
    /// <typeparam name="TResult">Result type: a scalar for one field or a class with matching properties.</typeparam>
    /// <param name="db">Data access.</param>
    /// <param name="query">Query definition. Sorting and paging are ignored.</param>
    /// <param name="fields">Public field names to select.</param>
    /// <param name="scope">Mandatory row filter.</param>
    /// <param name="allowDeleted">Whether the query may include deleted rows.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Selected values.</returns>
    public static Task<IReadOnlyList<TResult>> SelectAsync<T, TResult>(
        this IDataAccess db,
        QueryRequest query,
        IReadOnlyList<string> fields,
        CrudScope? scope = null,
        bool allowDeleted = false,
        CancellationToken cancellationToken = default) where T : class, new()
    {
        var builder = new QueryBuilder<T>(db.TenantId, db.Options, scope, allowDeleted);
        var sql = builder.BuildSelect(query, fields);
        return db.QueryAsync<TResult>(sql, builder.Parameters, cancellationToken);
    }

    /// <summary>Runs an aggregate query on the read replica.</summary>
    /// <typeparam name="T">DTO type.</typeparam>
    /// <param name="db">Data access.</param>
    /// <param name="query">Query definition with <c>CompareBy</c>, <c>MeasureBy</c> or <c>Interval</c>.</param>
    /// <param name="scope">Mandatory row filter.</param>
    /// <param name="allowDeleted">Whether the query may include deleted rows.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Aggregated rows keyed by title.</returns>
    public static async Task<IReadOnlyList<IDictionary<string, object?>>> AggregateAsync<T>(
        this IDataAccess db,
        QueryRequest query,
        CrudScope? scope = null,
        bool allowDeleted = false,
        CancellationToken cancellationToken = default) where T : class, new()
    {
        var builder = new QueryBuilder<T>(db.TenantId, db.Options, scope, allowDeleted);
        var (sql, columns) = builder.BuildAggregate(query);
        var rows = await db.QueryAsync<object>(sql, builder.Parameters, cancellationToken, role: DbRole.ReadOnly).ConfigureAwait(false);
        var result = new List<IDictionary<string, object?>>(rows.Count);
        foreach (var row in rows)
        {
            var source = (IDictionary<string, object?>)row;
            var target = new Dictionary<string, object?>(columns.Count);
            foreach (var (alias, title) in columns) target[title] = source[alias];
            result.Add(target);
        }

        return result;
    }

    /// <summary>Loads one row by id.</summary>
    /// <typeparam name="T">DTO type.</typeparam>
    /// <param name="db">Data access.</param>
    /// <param name="id">Row id.</param>
    /// <param name="scope">Mandatory row filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The row or null.</returns>
    public static Task<T?> GetByIdAsync<T>(
        this IDataAccess db,
        int id,
        CrudScope? scope = null,
        CancellationToken cancellationToken = default) where T : class, new()
    {
        var table = TableMetadata<T>.Instance;
        var cmd = new SqlCommandBuilder();
        var where = Mandatory<T>(db, cmd, scope);
        where.Insert(0, $"{table.Id.Sql} = {cmd.Param(table.Id, id)}");
        return db.QueryFirstOrDefaultAsync<T>($"{table.SelectFrom} WHERE {Join(where)}", cmd.Parameters, cancellationToken);
    }

    /// <summary>Inserts the fields present in <paramref name="input"/>.</summary>
    /// <typeparam name="T">DTO type.</typeparam>
    /// <param name="db">Data access.</param>
    /// <param name="input">JSON object.</param>
    /// <param name="user">User name for audit columns.</param>
    /// <param name="scope">Mandatory row filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The inserted row.</returns>
    public static Task<T> InsertAsync<T>(
        this IDataAccess db,
        JsonElement input,
        string user,
        CrudScope? scope = null,
        CancellationToken cancellationToken = default) where T : class, new()
        => db.InsertAsync(CrudChanges<T>.ForInsert(input), user, scope, cancellationToken);

    /// <summary>Inserts the changed fields of <paramref name="changes"/>.</summary>
    /// <typeparam name="T">DTO type.</typeparam>
    /// <param name="db">Data access.</param>
    /// <param name="changes">Insert changes.</param>
    /// <param name="user">User name for audit columns.</param>
    /// <param name="scope">Mandatory row filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The inserted row.</returns>
    public static async Task<T> InsertAsync<T>(
        this IDataAccess db,
        CrudChanges<T> changes,
        string user,
        CrudScope? scope = null,
        CancellationToken cancellationToken = default) where T : class, new()
    {
        var table = TableMetadata<T>.Instance;
        var cmd = new SqlCommandBuilder();
        var columns = new List<string>();
        var values = new List<string>();
        void Add(FieldMetadata? field, object? value)
        {
            if (field is null) return;
            columns.Add(field.QuotedColumn);
            values.Add(cmd.Param(field, FieldValue.Coerce(field, value)));
        }

        foreach (var field in changes.ChangedFields)
        {
            columns.Add(field.QuotedColumn);
            values.Add(cmd.Param(field, field.Get(changes.Item)));
        }

        var now = DateTime.Now;
        Add(table.CreatedBy, user);
        Add(table.CreatedDate, now);
        Add(table.ModifiedBy, user);
        Add(table.ModifiedDate, now);
        Add(table.IsDeleted, false);
        Add(table.IsDisabled, false);
        Add(table.TenantId, db.TenantId);

        var insert = columns.Count == 0
            ? $"INSERT INTO {table.QuotedTable} DEFAULT VALUES;"
            : $"INSERT INTO {table.QuotedTable} ({string.Join(", ", columns)}) VALUES ({string.Join(", ", values)});";
        var id = await db.ExecuteScalarAsync<int>($"{insert} SELECT CAST(SCOPE_IDENTITY() AS INT);", cmd.Parameters, cancellationToken)
            .ConfigureAwait(false);

        var check = new SqlCommandBuilder();
        var where = Mandatory<T>(db, check, scope);
        where.Insert(0, $"{table.Id.Sql} = {check.Param(table.Id, id)}");
        var row = await db.QueryFirstOrDefaultAsync<T>(
            $"{table.SelectFrom} WHERE {Join(where)}", check.Parameters, cancellationToken, role: DbRole.Primary).ConfigureAwait(false);
        return row ?? throw new CrudException("The new row is outside the allowed scope.", 403);
    }

    /// <summary>Updates the fields present in <paramref name="input"/>.</summary>
    /// <typeparam name="T">DTO type.</typeparam>
    /// <param name="db">Data access.</param>
    /// <param name="id">Row id.</param>
    /// <param name="input">JSON object.</param>
    /// <param name="user">User name for audit columns.</param>
    /// <param name="scope">Mandatory row filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>False when the row does not exist.</returns>
    public static Task<bool> PatchAsync<T>(
        this IDataAccess db,
        int id,
        JsonElement input,
        string user,
        CrudScope? scope = null,
        CancellationToken cancellationToken = default) where T : class, new()
        => db.PatchAsync(id, CrudChanges<T>.ForPatch(new T(), input), user, scope, cancellationToken);

    /// <summary>Updates the changed fields of <paramref name="changes"/>.</summary>
    /// <typeparam name="T">DTO type.</typeparam>
    /// <param name="db">Data access.</param>
    /// <param name="id">Row id.</param>
    /// <param name="changes">Patch changes.</param>
    /// <param name="user">User name for audit columns.</param>
    /// <param name="scope">Mandatory row filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>False when the row does not exist.</returns>
    public static async Task<bool> PatchAsync<T>(
        this IDataAccess db,
        int id,
        CrudChanges<T> changes,
        string user,
        CrudScope? scope = null,
        CancellationToken cancellationToken = default) where T : class, new()
    {
        var table = TableMetadata<T>.Instance;
        var cmd = new SqlCommandBuilder();
        var sets = changes.ChangedFields.Select(f => $"{f.Sql} = {cmd.Param(f, f.Get(changes.Item))}").ToList();
        AddModified(table, cmd, sets, user);
        var where = Mandatory<T>(db, cmd, scope);
        where.Insert(0, $"{table.Id.Sql} = {cmd.Param(table.Id, id)}");

        if (sets.Count == 0)
        {
            var found = await db.ExecuteScalarAsync<int>(
                $"SELECT COUNT(1) FROM {table.From} WHERE {Join(where)}", cmd.Parameters, cancellationToken).ConfigureAwait(false);
            return found > 0;
        }

        var affected = await db.ExecuteAsync(
            $"UPDATE t SET {string.Join(", ", sets)} FROM {table.From} WHERE {Join(where)}", cmd.Parameters, cancellationToken)
            .ConfigureAwait(false);
        return affected > 0;
    }

    /// <summary>Soft-deletes rows, or hard-deletes them when the table has no <c>IsDeleted</c>.</summary>
    /// <typeparam name="T">DTO type.</typeparam>
    /// <param name="db">Data access.</param>
    /// <param name="ids">Row ids.</param>
    /// <param name="user">User name for audit columns.</param>
    /// <param name="scope">Mandatory row filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Affected rows.</returns>
    public static Task<int> DeleteAsync<T>(
        this IDataAccess db,
        IEnumerable<int> ids,
        string user,
        CrudScope? scope = null,
        CancellationToken cancellationToken = default) where T : class, new()
    {
        var table = TableMetadata<T>.Instance;
        var list = NormalizeIds(ids, db.Options);
        var cmd = new SqlCommandBuilder();
        var where = Mandatory<T>(db, cmd, scope);
        where.Insert(0, cmd.In(table.Id, list.Cast<object>().ToArray(), forceJson: true));

        string sql;
        if (table.IsDeleted is { } deleted)
        {
            var sets = new List<string> { $"{deleted.Sql} = 1" };
            AddModified(table, cmd, sets, user);
            sql = $"UPDATE t SET {string.Join(", ", sets)} FROM {table.From} WHERE {Join(where)}";
        }
        else
        {
            sql = $"DELETE t FROM {table.From} WHERE {Join(where)}";
        }

        return db.ExecuteAsync(sql, cmd.Parameters, cancellationToken);
    }

    /// <summary>Sets <c>IsDisabled</c> on rows.</summary>
    /// <typeparam name="T">DTO type.</typeparam>
    /// <param name="db">Data access.</param>
    /// <param name="ids">Row ids.</param>
    /// <param name="disabled">New value.</param>
    /// <param name="user">User name for audit columns.</param>
    /// <param name="scope">Mandatory row filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Affected rows.</returns>
    public static Task<int> SetDisabledAsync<T>(
        this IDataAccess db,
        IEnumerable<int> ids,
        bool disabled,
        string user,
        CrudScope? scope = null,
        CancellationToken cancellationToken = default) where T : class, new()
    {
        var table = TableMetadata<T>.Instance;
        var field = table.IsDisabled ?? throw new CrudException("This resource cannot be disabled.");
        var list = NormalizeIds(ids, db.Options);
        var cmd = new SqlCommandBuilder();
        var sets = new List<string> { $"{field.Sql} = {cmd.Param(field, disabled)}" };
        AddModified(table, cmd, sets, user);
        var where = Mandatory<T>(db, cmd, scope);
        where.Insert(0, cmd.In(table.Id, list.Cast<object>().ToArray(), forceJson: true));
        return db.ExecuteAsync(
            $"UPDATE t SET {string.Join(", ", sets)} FROM {table.From} WHERE {Join(where)}", cmd.Parameters, cancellationToken);
    }

    /// <summary>Validates and de-duplicates a batch of ids.</summary>
    /// <param name="ids">Input ids.</param>
    /// <param name="options">DAL options.</param>
    /// <returns>Distinct ids.</returns>
    public static int[] NormalizeIds(IEnumerable<int>? ids, DalOptions options)
    {
        var list = ids?.Distinct().ToArray() ?? [];
        if (list.Length == 0) throw new CrudException("Ids is required.");
        if (list.Length > options.MaxBatchIds) throw new CrudException($"Ids cannot contain more than {options.MaxBatchIds} items.");
        return list;
    }

    internal static List<string> Mandatory<T>(IDataAccess db, SqlCommandBuilder cmd, CrudScope? scope, bool includeDeleted = false)
        where T : class, new()
        => Mandatory<T>(db.TenantId, cmd, scope, includeDeleted);

    internal static List<string> Mandatory<T>(string tenantId, SqlCommandBuilder cmd, CrudScope? scope, bool includeDeleted)
        where T : class, new()
    {
        var table = TableMetadata<T>.Instance;
        var where = new List<string>();
        if (table.TenantId is { } tenant)
        {
            where.Add($"{tenant.Sql} = {cmd.Param(tenant, FieldValue.FromString(tenant, tenantId))}");
        }

        if (table.IsDeleted is { } deleted && !includeDeleted)
        {
            where.Add($"{deleted.Sql} = 0");
        }

        if (scope is null) return where;

        foreach (var condition in scope.Conditions)
        {
            var field = table.Find(condition.Field)
                ?? throw new InvalidOperationException($"Scope field '{condition.Field}' is not mapped on {typeof(T).Name}.");
            if (condition.IsList)
            {
                var values = condition.Values.Where(v => v is not null).Select(v => FieldValue.Coerce(field, v)!).ToArray();
                where.Add(cmd.In(field, values));
            }
            else if (condition.Values[0] is null)
            {
                where.Add($"{field.Sql} IS NULL");
            }
            else
            {
                where.Add($"{field.Sql} = {cmd.Param(field, FieldValue.Coerce(field, condition.Values[0]))}");
            }
        }

        foreach (var (sql, parameters) in scope.Raw)
        {
            where.Add($"({sql})");
            cmd.AddRange(parameters);
        }

        return where;
    }

    internal static string Join(List<string> where) => where.Count == 0 ? "1 = 1" : string.Join(" AND ", where);

    private static void AddModified<T>(TableMetadata<T> table, SqlCommandBuilder cmd, List<string> sets, string user)
        where T : class, new()
    {
        if (table.ModifiedBy is { } by) sets.Add($"{by.Sql} = {cmd.Param(by, FieldValue.Coerce(by, user))}");
        if (table.ModifiedDate is { } at) sets.Add($"{at.Sql} = {cmd.Param(at, FieldValue.Coerce(at, DateTime.Now))}");
    }
}

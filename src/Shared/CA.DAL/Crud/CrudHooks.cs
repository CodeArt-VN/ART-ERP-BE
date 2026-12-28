using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace CA.DAL;

/// <summary>Per-request context passed to CRUD hooks.</summary>
public sealed class CrudContext
{
    /// <summary>Data access of the request.</summary>
    public required IDataAccess Db { get; init; }

    /// <summary>Current HTTP context.</summary>
    public required HttpContext Http { get; init; }

    /// <summary>Current user name.</summary>
    public required string User { get; init; }

    /// <summary>All query-string parameters, including keys the query builder ignored.</summary>
    public required IReadOnlyDictionary<string, string> Query { get; init; }

    /// <summary>Request cancellation token.</summary>
    public CancellationToken CancellationToken { get; init; }
}

/// <summary>Context for insert and update hooks.</summary>
/// <typeparam name="T">DTO type.</typeparam>
public sealed class CrudSaveContext<T> where T : class, new()
{
    /// <summary>Request context.</summary>
    public required CrudContext Context { get; init; }

    /// <summary>Changes being written.</summary>
    public required CrudChanges<T> Changes { get; init; }

    /// <summary>The DTO being saved.</summary>
    public T Item => Changes.Item;

    /// <summary>Whether this is an insert.</summary>
    public bool IsCreate => Changes.IsCreate;

    /// <summary>Copy of the row before the update. Null for inserts.</summary>
    public T? Original => Changes.Original;

    /// <summary>Returns the fields whose value differs from <see cref="Original"/>. Empty for inserts.</summary>
    /// <returns>The changed fields with their old and new values.</returns>
    public IReadOnlyList<CrudFieldChange> Diff() => Changes.Diff();

    /// <summary>The raw request body, including fields that are not columns.</summary>
    public JsonElement Body => Changes.Body;

    /// <summary>Reads one field of the raw request body, ignoring case.</summary>
    /// <typeparam name="TValue">Target type.</typeparam>
    /// <param name="name">Field name.</param>
    /// <returns>The value, or default when the field is missing or null.</returns>
    public TValue? ReadBody<TValue>(string name)
    {
        if (Body.ValueKind != JsonValueKind.Object) return default;
        foreach (var property in Body.EnumerateObject())
        {
            if (!property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            if (property.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return default;
            try
            {
                return property.Value.Deserialize<TValue>(QueryRequest.JsonOptions);
            }
            catch (JsonException ex)
            {
                throw new CrudException($"Invalid '{name}': {ex.Path}");
            }
        }

        return default;
    }
}

/// <summary>Context for a custom list hook. Its queries always keep the domain scope.</summary>
/// <typeparam name="T">DTO type.</typeparam>
public sealed class CrudListContext<T> where T : class, new()
{
    /// <summary>Request context.</summary>
    public required CrudContext Context { get; init; }

    /// <summary>Query parsed from the request.</summary>
    public required QueryRequest Query { get; init; }

    /// <summary>Mandatory row filter of the domain.</summary>
    public CrudScope? Scope { get; init; }

    /// <summary>Whether the domain allows listing deleted rows.</summary>
    public bool AllowIncludeDeleted { get; init; }

    /// <summary>Lists rows with sorting and paging.</summary>
    /// <param name="query">Query to run. Defaults to <see cref="Query"/>.</param>
    /// <param name="filter">Extra filter added to <see cref="Scope"/>.</param>
    /// <returns>Matching rows.</returns>
    public Task<IReadOnlyList<T>> ListAsync(QueryRequest? query = null, CrudScope? filter = null)
        => Context.Db.ListAsync<T>(query ?? Query, CrudScope.Combine(Scope, filter), AllowIncludeDeleted, Context.CancellationToken);

    /// <summary>Selects some fields of every matching row, without sorting or paging.</summary>
    /// <typeparam name="TResult">Result type.</typeparam>
    /// <param name="query">Query to run.</param>
    /// <param name="fields">Public field names to select.</param>
    /// <returns>Selected values.</returns>
    public Task<IReadOnlyList<TResult>> SelectAsync<TResult>(QueryRequest query, params string[] fields)
        => Context.Db.SelectAsync<T, TResult>(query, fields, Scope, AllowIncludeDeleted, Context.CancellationToken);
}

/// <summary>Context for delete hooks.</summary>
public sealed class CrudDeleteContext
{
    /// <summary>Request context.</summary>
    public required CrudContext Context { get; init; }

    /// <summary>Ids being deleted.</summary>
    public required IReadOnlyList<int> Ids { get; init; }
}

/// <summary>Domain hooks and options for <c>MapCrud</c>.</summary>
/// <typeparam name="T">DTO type.</typeparam>
public sealed class CrudHooks<T> where T : class, new()
{
    /// <summary>Returns the mandatory row filter for the request.</summary>
    public Func<CrudContext, Task<CrudScope?>>? Scope { get; init; }

    /// <summary>Replaces the list, search and query endpoints. <see cref="AfterLoad"/> still runs on the result.</summary>
    public Func<CrudListContext<T>, Task<IReadOnlyList<T>>>? List { get; init; }

    /// <summary>Returns a validation error, or null when valid. Runs after <see cref="BeforeSave"/>.</summary>
    public Func<CrudSaveContext<T>, string?>? Validate { get; init; }

    /// <summary>Runs before insert or update, inside the transaction. Fields changed here are written.</summary>
    public Func<CrudSaveContext<T>, Task>? BeforeSave { get; init; }

    /// <summary>Runs after insert or update, inside the transaction.</summary>
    public Func<CrudSaveContext<T>, Task>? AfterSave { get; init; }

    /// <summary>Runs before delete, inside the transaction.</summary>
    public Func<CrudDeleteContext, Task>? BeforeDelete { get; init; }

    /// <summary>Runs after delete, inside the transaction.</summary>
    public Func<CrudDeleteContext, Task>? AfterDelete { get; init; }

    /// <summary>Runs after rows are loaded for a response.</summary>
    public Func<CrudContext, IReadOnlyList<T>, Task>? AfterLoad { get; init; }

    /// <summary>Enables <c>POST /aggregate</c>.</summary>
    public bool AllowAggregate { get; init; }

    /// <summary>Allows clients to include deleted rows.</summary>
    public bool AllowIncludeDeleted { get; init; }
}

/// <summary>Body of batch delete, disable and enable calls.</summary>
public sealed class IdsRequest
{
    /// <summary>Row ids.</summary>
    public List<int>? Ids { get; set; }
}

/// <summary>Schema returned to the query builder UI.</summary>
public sealed class CrudSchema
{
    /// <summary>Schema code.</summary>
    public required string Code { get; init; }

    /// <summary>Queryable fields.</summary>
    public required IReadOnlyList<CrudSchemaField> Fields { get; init; }
}

/// <summary>One queryable field.</summary>
public sealed class CrudSchemaField
{
    /// <summary>Field name sent back in queries.</summary>
    public required string Code { get; init; }

    /// <summary>Display label.</summary>
    public required string Name { get; init; }

    /// <summary>Normalized data type.</summary>
    public required string DataType { get; init; }

    /// <summary>Allowed filter operators.</summary>
    public required IReadOnlyList<string> Operators { get; init; }

    /// <summary>Whether sorting is allowed.</summary>
    public bool CanSort { get; init; }

    /// <summary>Whether grouping is allowed.</summary>
    public bool CanGroup { get; init; }

    /// <summary>Whether aggregation is allowed.</summary>
    public bool CanAggregate { get; init; }
}

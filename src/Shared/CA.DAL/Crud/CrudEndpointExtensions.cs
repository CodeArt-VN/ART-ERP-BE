using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CA.DAL;

/// <summary>Registers the standard CRUD endpoints for a DTO.</summary>
public static class CrudEndpointExtensions
{
    /// <summary>Maps list, query, schema, get, create, update, delete and disable endpoints.</summary>
    /// <typeparam name="T">DTO type marked with <c>[Table]</c>.</typeparam>
    /// <param name="app">Route builder.</param>
    /// <param name="route">Base route, for example <c>/api/v1/PM/Task</c>.</param>
    /// <param name="hooks">Domain hooks and options.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapCrud<T>(this IEndpointRouteBuilder app, string route, CrudHooks<T>? hooks = null)
        where T : class, new()
    {
        var table = TableMetadata<T>.Instance;
        var handler = new CrudHandler<T>(route.TrimEnd('/'), hooks ?? new CrudHooks<T>());
        var group = app.MapGroup(handler.Route).RequireAuthorization().WithTags(handler.Name);
        group.AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context);
            }
            catch (CrudException ex)
            {
                return Results.Problem(detail: ex.Message, statusCode: ex.StatusCode, title: "Invalid request");
            }
        });

        group.MapGet("", handler.List).WithSummary($"Lists {handler.Name} using query-string filters.").Produces<IReadOnlyList<T>>();
        group.MapGet("/Search", handler.List).WithSummary($"Searches {handler.Name}.").Produces<IReadOnlyList<T>>();
        group.MapPost("/query", handler.Query).WithSummary($"Lists {handler.Name} using a query definition.")
            .Accepts<QueryRequest>("application/json").Produces<IReadOnlyList<T>>();
        group.MapGet("/schema", handler.Schema).WithSummary($"Returns the queryable fields of {handler.Name}.").Produces<CrudSchema>();
        group.MapGet("/{id:int}", handler.Get).WithSummary($"Gets one {handler.Name}.").Produces<T>();
        group.MapPost("", handler.Create).WithSummary($"Creates a {handler.Name}.")
            .Accepts<T>("application/json").Produces<T>(StatusCodes.Status201Created);
        group.MapPut("/{id:int}", handler.Update).WithSummary($"Updates the sent fields of a {handler.Name}.")
            .Accepts<T>("application/json").Produces(StatusCodes.Status204NoContent);
        group.MapPatch("/{id:int}", handler.Update).WithSummary($"Updates the sent fields of a {handler.Name}.")
            .Accepts<T>("application/json").Produces(StatusCodes.Status204NoContent);
        group.MapDelete("", handler.Delete).WithSummary($"Deletes several {handler.Name}.").Produces(StatusCodes.Status204NoContent);
        group.MapDelete("/{id:int}", handler.DeleteOne).WithSummary($"Deletes one {handler.Name}.").Produces(StatusCodes.Status204NoContent);

        if (table.IsDisabled is not null)
        {
            group.MapPut("/Disable", handler.Disable).WithSummary($"Disables several {handler.Name}.").Produces(StatusCodes.Status204NoContent);
            group.MapPut("/Enable", handler.Enable).WithSummary($"Enables several {handler.Name}.").Produces(StatusCodes.Status204NoContent);
            group.MapPut("/Disable/{id:int}", handler.DisableOne).WithSummary($"Disables one {handler.Name}.").Produces(StatusCodes.Status204NoContent);
            group.MapPut("/Enable/{id:int}", handler.EnableOne).WithSummary($"Enables one {handler.Name}.").Produces(StatusCodes.Status204NoContent);
        }

        if (handler.Hooks.AllowAggregate)
        {
            group.MapPost("/aggregate", handler.Aggregate).WithSummary($"Aggregates {handler.Name}.")
                .Accepts<QueryRequest>("application/json");
        }

        return group;
    }
}

internal sealed class CrudHandler<T> where T : class, new()
{
    private readonly TableMetadata<T> _table = TableMetadata<T>.Instance;
    private readonly CrudSchema _schema;

    public CrudHandler(string route, CrudHooks<T> hooks)
    {
        Route = route;
        Hooks = hooks;
        Name = route[(route.LastIndexOf('/') + 1)..];
        var tableName = _table.TableName[(_table.TableName.LastIndexOf('.') + 1)..];
        _schema = new CrudSchema
        {
            Code = tableName.StartsWith("tbl_", StringComparison.OrdinalIgnoreCase) ? tableName[4..] : tableName,
            Fields = _table.Fields
                .Where(f => f.Type != FieldType.Binary && (!f.Hidden || (f == _table.IsDeleted && hooks.AllowIncludeDeleted)))
                .Where(f => f.CanFilter || f.CanSort || f.CanGroup || f.CanAggregate)
                .Select(f => new CrudSchemaField
                {
                    Code = f.Name,
                    Name = f.Label,
                    DataType = f.Type.ToString().ToLowerInvariant(),
                    Operators = f.CanFilter ? QueryOperators.For(f.Type) : [],
                    CanSort = f.CanSort,
                    CanGroup = f.CanGroup,
                    CanAggregate = f.CanAggregate
                })
                .ToArray()
        };
    }

    public string Route { get; }
    public string Name { get; }
    public CrudHooks<T> Hooks { get; }

    public async Task<IResult> List(IDataAccess db, HttpContext http)
    {
        var ctx = Context(db, http);
        return await ListCore(ctx, LegacyQuery.Parse<T>(ctx.Query, Hooks.AllowIncludeDeleted));
    }

    public async Task<IResult> Query(JsonElement body, IDataAccess db, HttpContext http)
        => await ListCore(Context(db, http), ReadQuery(body));

    public async Task<IResult> Aggregate(JsonElement body, IDataAccess db, HttpContext http)
    {
        var ctx = Context(db, http);
        var query = ReadQuery(body);
        return Results.Ok(await db.AggregateAsync<T>(query, await Scope(ctx), Hooks.AllowIncludeDeleted, ctx.CancellationToken));
    }

    public IResult Schema() => Results.Ok(_schema);

    public async Task<IResult> Get(int id, IDataAccess db, HttpContext http)
    {
        var ctx = Context(db, http);
        var row = await db.GetByIdAsync<T>(id, await Scope(ctx), ctx.CancellationToken);
        if (row is null) return NotFound();
        await AfterLoad(ctx, [row]);
        return Results.Ok(row);
    }

    public async Task<IResult> Create(JsonElement body, IDataAccess db, HttpContext http)
    {
        var ctx = Context(db, http);
        var changes = CrudChanges<T>.ForInsert(body);
        var scope = await Scope(ctx);
        var row = await InTransaction(ctx, async () =>
        {
            var save = await Prepare(ctx, changes);
            var created = await db.InsertAsync(changes, ctx.User, scope, ctx.CancellationToken);
            _table.Id.Set(changes.Item, _table.Id.Get(created));
            if (Hooks.AfterSave is { } after)
            {
                await after(save);
                created = await db.GetByIdAsync<T>((int)_table.Id.Get(created)!, scope, ctx.CancellationToken) ?? created;
            }

            return created;
        });
        await AfterLoad(ctx, [row]);
        return Results.Created($"{Route}/{_table.Id.Get(row)}", row);
    }

    public async Task<IResult> Update(int id, JsonElement body, IDataAccess db, HttpContext http)
    {
        var ctx = Context(db, http);
        if (body.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in body.EnumerateObject())
            {
                if (property.Name.Equals(_table.Id.Name, StringComparison.OrdinalIgnoreCase)
                    && property.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
                    && FieldValue.FromJson(_table.Id, property.Value) is int sent && sent != 0 && sent != id)
                {
                    throw new CrudException("Id in the body does not match the route.");
                }
            }
        }

        var scope = await Scope(ctx);
        IReadOnlyList<CrudFieldChange> diff = [];
        var found = await InTransaction(ctx, async () =>
        {
            var existing = await db.GetByIdAsync<T>(id, scope, ctx.CancellationToken);
            if (existing is null) return false;
            var changes = CrudChanges<T>.ForPatch(existing, body);
            var save = await Prepare(ctx, changes);
            diff = changes.Diff();
            if (!await db.PatchAsync(id, changes, ctx.User, scope, ctx.CancellationToken)) return false;
            if (scope is not null && await db.GetByIdAsync<T>(id, scope, ctx.CancellationToken) is null)
            {
                throw new CrudException("The updated row is outside the allowed scope.", 403);
            }

            if (Hooks.AfterSave is { } after) await after(save);
            return true;
        });
        if (!found) return NotFound();
        CrudChangeLog.Write(ctx, _table.TableName, id, diff);
        return Results.NoContent();
    }

    public Task<IResult> Delete([FromBody] IdsRequest body, IDataAccess db, HttpContext http)
        => DeleteCore(body.Ids, Context(db, http));

    public Task<IResult> DeleteOne(int id, IDataAccess db, HttpContext http)
        => DeleteCore([id], Context(db, http));

    public Task<IResult> Disable([FromBody] IdsRequest body, IDataAccess db, HttpContext http)
        => DisableCore(body.Ids, true, Context(db, http));

    public Task<IResult> Enable([FromBody] IdsRequest body, IDataAccess db, HttpContext http)
        => DisableCore(body.Ids, false, Context(db, http));

    public Task<IResult> DisableOne(int id, IDataAccess db, HttpContext http)
        => DisableCore([id], true, Context(db, http));

    public Task<IResult> EnableOne(int id, IDataAccess db, HttpContext http)
        => DisableCore([id], false, Context(db, http));

    private async Task<IResult> ListCore(CrudContext ctx, QueryRequest query)
    {
        var list = new CrudListContext<T>
        {
            Context = ctx,
            Query = query,
            Scope = await Scope(ctx),
            AllowIncludeDeleted = Hooks.AllowIncludeDeleted
        };
        var rows = Hooks.List is { } custom ? await custom(list) : await list.ListAsync();
        await AfterLoad(ctx, rows);
        return Results.Ok(rows);
    }

    private async Task<IResult> DeleteCore(IEnumerable<int>? ids, CrudContext ctx)
    {
        var list = CrudExtensions.NormalizeIds(ids, ctx.Db.Options);
        var scope = await Scope(ctx);
        var affected = await InTransaction(ctx, async () =>
        {
            var delete = new CrudDeleteContext { Context = ctx, Ids = list };
            if (Hooks.BeforeDelete is { } before) await before(delete);
            var count = await ctx.Db.DeleteAsync<T>(list, ctx.User, scope, ctx.CancellationToken);
            if (count > 0 && Hooks.AfterDelete is { } after) await after(delete);
            return count;
        });
        return affected > 0 ? Results.NoContent() : NotFound();
    }

    private async Task<IResult> DisableCore(IEnumerable<int>? ids, bool disabled, CrudContext ctx)
    {
        var list = CrudExtensions.NormalizeIds(ids, ctx.Db.Options);
        var affected = await ctx.Db.SetDisabledAsync<T>(list, disabled, ctx.User, await Scope(ctx), ctx.CancellationToken);
        return affected > 0 ? Results.NoContent() : NotFound();
    }

    private async Task<CrudSaveContext<T>> Prepare(CrudContext ctx, CrudChanges<T> changes)
    {
        var save = new CrudSaveContext<T> { Context = ctx, Changes = changes };
        if (Hooks.BeforeSave is { } before)
        {
            var snapshot = changes.Snapshot();
            await before(save);
            changes.MarkModified(snapshot);
        }

        changes.Validate();
        if (Hooks.Validate?.Invoke(save) is { } error) throw new CrudException(error);
        return save;
    }

    private async Task<CrudScope?> Scope(CrudContext ctx) => Hooks.Scope is { } scope ? await scope(ctx) : null;

    private async Task AfterLoad(CrudContext ctx, IReadOnlyList<T> rows)
    {
        if (Hooks.AfterLoad is { } after && rows.Count > 0) await after(ctx, rows);
    }

    private static async Task<TResult> InTransaction<TResult>(CrudContext ctx, Func<Task<TResult>> work)
    {
        await using var tx = await ctx.Db.BeginTransactionAsync(ctx.CancellationToken);
        try
        {
            var result = await work();
            await tx.CommitAsync(ctx.CancellationToken);
            return result;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private static QueryRequest ReadQuery(JsonElement body)
    {
        try
        {
            return body.Deserialize<QueryRequest>(QueryRequest.JsonOptions) ?? throw new CrudException("Query is required.");
        }
        catch (JsonException ex)
        {
            throw new CrudException($"Invalid query: {ex.Path}");
        }
    }

    private static CrudContext Context(IDataAccess db, HttpContext http)
    {
        var user = http.User;
        return new CrudContext
        {
            Db = db,
            Http = http,
            User = user.Identity?.Name
                ?? user.FindFirst("unique_name")?.Value
                ?? user.FindFirst("name")?.Value
                ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? user.FindFirst("sub")?.Value
                ?? "system",
            Query = http.Request.Query.ToDictionary(q => q.Key, q => q.Value.ToString(), StringComparer.OrdinalIgnoreCase),
            CancellationToken = http.RequestAborted
        };
    }

    private static IResult NotFound()
        => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found", detail: "No matching row was found.");
}

using System.Text.Json;
using System.Text.Json.Serialization;
using CA.DAL;
using CA.PM.Features.SpaceStatus;
using CA.PM.Features.Workspace;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.PM.Features.Space;

/// <summary>Business rules for spaces.</summary>
public static partial class BS_Space
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    /// <summary>CRUD hooks for spaces.</summary>
    public static readonly CrudHooks<SpaceDto> Hooks = new()
    {
        AfterLoad = AfterLoad,
        BeforeSave = BeforeSave,
        Validate = Validate,
        AfterSave = AfterSave
    };

    /// <summary>Attaches non-deleted space statuses, ordered by Sort.</summary>
    /// <param name="ctx">Request context.</param>
    /// <param name="rows">Spaces loaded for the response.</param>
    /// <returns>A task that completes when statuses are attached.</returns>
    public static async AsyncTask AfterLoad(CrudContext ctx, IReadOnlyList<SpaceDto> rows)
    {
        var ids = rows.Select(r => r.Id).Where(id => id > 0).Distinct().ToArray();
        if (ids.Length == 0) return;

        var statuses = await ctx.Db.QueryAsync<SpaceStatusDto>(
            """
            SELECT * FROM dbo.tbl_PM_SpaceStatus
            WHERE IsDeleted = 0 AND IDSpace IN @Ids
            ORDER BY Sort, Id
            """,
            new { Ids = ids }, ctx.CancellationToken);

        var bySpace = statuses
            .Where(s => s.IDSpace is int)
            .GroupBy(s => s.IDSpace!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var space in rows)
        {
            space.SpaceStatus = bySpace.TryGetValue(space.Id, out var list) ? list : [];
        }
    }

    /// <summary>Validates a space before saving.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null when valid.</returns>
    public static string? Validate(CrudSaveContext<SpaceDto> save)
    {
        if (string.IsNullOrWhiteSpace(save.Item.Code))
        {
            return "Code is required.";
        }

        if (string.IsNullOrWhiteSpace(save.Item.Name))
        {
            return "Name is required.";
        }

        if (save.Item.IDWorkspace is int wsId && wsId > 0)
        {
            var workspace = save.Context.Db.GetByIdAsync<WorkspaceDto>(wsId, cancellationToken: save.Context.CancellationToken).GetAwaiter().GetResult();
            if (workspace is null)
            {
                return $"Workspace with Id {wsId} not found.";
            }
        }

        foreach (var item in EnumerateNested(save.Body, "SpaceStatus"))
        {
            if (item.ValueKind != JsonValueKind.Object) return "SpaceStatus must be a list of objects.";

            var status = item.Deserialize<SpaceStatusDto>(JsonOptions) ?? new SpaceStatusDto();
            if (status.Id > 0)
            {
                if (HasEmptySent(item, "Code")) return "Code is required.";
                if (HasEmptySent(item, "Name")) return "Name is required.";
                if (HasEmptySent(item, "Type")) return "Type is required.";
                continue;
            }

            if (string.IsNullOrWhiteSpace(status.Code)) return "Code is required.";
            if (string.IsNullOrWhiteSpace(status.Name)) return "Name is required.";
        }

        return null;
    }

    /// <summary>Fills defaults for new spaces.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask BeforeSave(CrudSaveContext<SpaceDto> save)
    {
        if (!save.IsCreate) return AsyncTask.CompletedTask;

        var space = save.Item;
        var changes = save.Changes;
        if (!changes.Has(nameof(SpaceDto.IsPrivate))) space.IsPrivate = false;
        return AsyncTask.CompletedTask;
    }

    /// <summary>Saves nested SpaceStatus rows and soft-deletes DeletedSpaceStatus ids.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A task that completes when nested statuses are written.</returns>
    public static async AsyncTask AfterSave(CrudSaveContext<SpaceDto> save)
    {
        var db = save.Context.Db;
        var ct = save.Context.CancellationToken;
        var spaceId = save.Item.Id;
        var user = save.Context.User;

        var ids = EnumerateNested(save.Body, "DeletedSpaceStatus")
            .Select(ReadId)
            .Where(id => id > 0)
            .Distinct()
            .ToArray();
        if (ids.Length > 0)
        {
            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_PM_SpaceStatus
                SET IsDeleted = 1, ModifiedBy = @User, ModifiedDate = @Now
                WHERE IsDeleted = 0 AND IDSpace = @IDSpace AND Id IN @Ids
                """,
                new { User = user, Now = DateTime.Now, IDSpace = spaceId, Ids = ids }, ct);
        }

        foreach (var item in EnumerateNested(save.Body, "SpaceStatus"))
        {
            if (item.ValueKind != JsonValueKind.Object) continue;

            var status = item.Deserialize<SpaceStatusDto>(JsonOptions) ?? new SpaceStatusDto();
            status.IDSpace = spaceId;
            if (string.IsNullOrWhiteSpace(status.Type)) status.Type = "Open";

            if (status.Id > 0)
            {
                var existing = await db.GetByIdAsync<SpaceStatusDto>(status.Id, cancellationToken: ct);
                if (existing is null || existing.IsDeleted || existing.IDSpace != spaceId)
                {
                    throw new CrudException("Line not found!");
                }

                await db.PatchAsync(status.Id, CrudChanges<SpaceStatusDto>.ForPatch(existing, item), user, cancellationToken: ct);
                continue;
            }

            await db.InsertAsync(CrudChanges<SpaceStatusDto>.ForInsert(status), user, cancellationToken: ct);
        }
    }

    /// <summary>Yields nested SpaceStatus or DeletedSpaceStatus items from an array or object payload.</summary>
    /// <param name="body">Request body.</param>
    /// <param name="name">Field name.</param>
    /// <returns>Nested items.</returns>
    private static IEnumerable<JsonElement> EnumerateNested(JsonElement body, string name)
    {
        if (body.ValueKind != JsonValueKind.Object) yield break;
        foreach (var property in body.EnumerateObject())
        {
            if (!property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            if (property.Value.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in property.Value.EnumerateArray()) yield return item;
            }
            else if (property.Value.ValueKind == JsonValueKind.Object)
            {
                foreach (var child in property.Value.EnumerateObject()) yield return child.Value;
            }

            yield break;
        }
    }

    /// <summary>Returns true when the body sent the field and its value is blank.</summary>
    /// <param name="item">Nested status object.</param>
    /// <param name="name">Field name.</param>
    /// <returns>True when the sent field is empty.</returns>
    private static bool HasEmptySent(JsonElement item, string name)
    {
        foreach (var property in item.EnumerateObject())
        {
            if (!property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            return property.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
                || (property.Value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(property.Value.GetString()));
        }

        return false;
    }

    private static int ReadId(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt32(out var id) => id,
        JsonValueKind.String when int.TryParse(value.GetString(), out var id) => id,
        JsonValueKind.Object when value.TryGetProperty("Id", out var nested) || value.TryGetProperty("id", out nested)
            => ReadId(nested),
        _ => 0
    };
}

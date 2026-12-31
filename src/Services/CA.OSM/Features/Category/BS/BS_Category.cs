using CA.DAL;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Category;

/// <summary>Business rules for notification categories.</summary>
public static partial class BS_Category
{
    /// <summary>CRUD hooks for categories.</summary>
    public static readonly CrudHooks<CategoryDto> Hooks = new()
    {
        BeforeSave = BeforeSave,
        Validate = Validate,
        AfterSave = save => Invalidate(save.Context),
        BeforeDelete = delete =>
        {
            OsmAccess.RequireAdmin(delete.Context);
            return Task.CompletedTask;
        },
        AfterDelete = delete => Invalidate(delete.Context)
    };

    /// <summary>Checks access and fills defaults.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A task that completes when checks pass.</returns>
    public static async Task BeforeSave(CrudSaveContext<CategoryDto> save)
    {
        OsmAccess.RequireAdmin(save.Context);
        var item = save.Item;
        if (save.IsCreate)
        {
            if (!save.Changes.Has(nameof(CategoryDto.Importance))) item.Importance = 3;
            if (!save.Changes.Has(nameof(CategoryDto.Vibration))) item.Vibration = true;
        }

        item.Code = item.Code?.Trim() ?? string.Empty;
        var db = save.Context.Db;
        var ct = save.Context.CancellationToken;
        var duplicate = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.tbl_OSM_Category WHERE Code = @Code AND IsDeleted = 0 AND Id <> @Id",
            new { item.Code, item.Id }, ct);
        if (duplicate > 0) throw new CrudException($"Category code '{item.Code}' already exists.", StatusCodes.Status409Conflict);

        if (item.IDParent is int parent)
        {
            if (parent == item.Id && !save.IsCreate) throw new CrudException("A category cannot be its own parent.");
            var exists = await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.tbl_OSM_Category WHERE Id = @Id AND IsDeleted = 0", new { Id = parent }, ct);
            if (exists == 0) throw new CrudException($"Parent category {parent} was not found.");
        }
    }

    /// <summary>Validates a category.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(CrudSaveContext<CategoryDto> save)
    {
        var item = save.Item;
        if (string.IsNullOrWhiteSpace(item.Code)) return "Code is required.";
        if (string.IsNullOrWhiteSpace(item.Name)) return "Name is required.";
        if (item.Importance is < 1 or > 5) return "Importance must be between 1 and 5.";
        return null;
    }

    private static Task Invalidate(CrudContext context)
    {
        context.Db.InvalidateCache(SqlHelpers.CategoryCacheKey);
        return Task.CompletedTask;
    }
}

using CA.DAL;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Template;

/// <summary>Business rules for notification templates.</summary>
public static partial class BS_Template
{
    /// <summary>CRUD hooks for templates.</summary>
    public static readonly CrudHooks<TemplateDto> Hooks = new()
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

    /// <summary>Checks access, normalizes fields and verifies uniqueness and the category.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A task that completes when checks pass.</returns>
    public static async Task BeforeSave(CrudSaveContext<TemplateDto> save)
    {
        OsmAccess.RequireAdmin(save.Context);
        var item = save.Item;
        if (save.IsCreate && string.IsNullOrWhiteSpace(item.Lang)) item.Lang = "vi";
        item.Code = item.Code?.Trim() ?? string.Empty;
        item.ChannelCode = Channels.Normalize(item.ChannelCode);
        item.Lang = item.Lang?.Trim().ToLowerInvariant() ?? string.Empty;

        var db = save.Context.Db;
        var ct = save.Context.CancellationToken;
        var category = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.tbl_OSM_Category WHERE Id = @Id AND IsDeleted = 0", new { Id = item.IDCategory }, ct);
        if (category == 0) throw new CrudException($"Category {item.IDCategory} was not found.");

        var duplicate = await db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1) FROM dbo.tbl_OSM_Template
            WHERE Code = @Code AND ChannelCode = @ChannelCode AND Lang = @Lang AND IsDeleted = 0 AND Id <> @Id
            """,
            new
            {
                Code = SqlHelpers.Ansi(item.Code, 100),
                ChannelCode = SqlHelpers.Ansi(item.ChannelCode, 30),
                Lang = SqlHelpers.Ansi(item.Lang, 10),
                item.Id
            }, ct);
        if (duplicate > 0) throw new CrudException("A template with the same Code, ChannelCode and Lang already exists.", StatusCodes.Status409Conflict);
    }

    /// <summary>Validates a template.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(CrudSaveContext<TemplateDto> save)
    {
        var item = save.Item;
        if (string.IsNullOrWhiteSpace(item.Code)) return "Code is required.";
        if (string.IsNullOrWhiteSpace(item.Name)) return "Name is required.";
        if (!Channels.All.Contains(item.ChannelCode)) return "ChannelCode must be one of INAPP, PUSH, EMAIL, SMS, WEBHOOK.";
        if (string.IsNullOrWhiteSpace(item.Lang)) return "Lang is required.";
        if (string.IsNullOrWhiteSpace(item.Body)) return "Body is required.";
        return null;
    }

    private static Task Invalidate(CrudContext context)
    {
        context.Db.InvalidateCachePrefix(SqlHelpers.TemplateCachePrefix);
        return Task.CompletedTask;
    }
}

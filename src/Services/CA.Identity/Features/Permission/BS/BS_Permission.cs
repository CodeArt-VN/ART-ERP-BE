using CA.DAL;
using CA.Identity.Infrastructure;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.Identity.Features.Permission;

/// <summary>Business rules for permissions.</summary>
public static partial class BS_Permission
{
    /// <summary>CRUD hooks for permissions.</summary>
    public static readonly CrudHooks<PermissionDto> Hooks = new()
    {
        Validate = Validate,
        AfterSave = AfterSave,
        AfterDelete = AfterDelete
    };

    /// <summary>Validates a permission before saving.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null when valid.</returns>
    public static string? Validate(CrudSaveContext<PermissionDto> save)
    {
        if (string.IsNullOrWhiteSpace(save.Item.Code) || !PermissionDto.CodePattern.IsMatch(save.Item.Code))
        {
            return "Code must use the form module.resource.action.";
        }

        if (string.IsNullOrWhiteSpace(save.Item.Name)) return "Name is required.";
        if (string.IsNullOrWhiteSpace(save.Item.Module)) return "Module is required.";

        var exists = save.Context.Db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1) FROM dbo.tbl_ID_Permission
            WHERE TenantId = @TenantId AND Code = @Code AND IsDeleted = 0 AND Id <> @Id
            """,
            new { save.Context.Db.TenantId, save.Item.Code, save.Item.Id },
            save.Context.CancellationToken,
            role: DbRole.ReadOnly).GetAwaiter().GetResult();
        return exists > 0 ? "Code already exists." : null;
    }

    /// <summary>Invalidates permission cache after a permission save.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask AfterSave(CrudSaveContext<PermissionDto> save)
    {
        save.Context.Db.InvalidatePermissionCache();
        return AsyncTask.CompletedTask;
    }

    /// <summary>Invalidates permission cache after a permission delete.</summary>
    /// <param name="delete">Delete context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask AfterDelete(CrudDeleteContext delete)
    {
        delete.Context.Db.InvalidatePermissionCache();
        return AsyncTask.CompletedTask;
    }
}

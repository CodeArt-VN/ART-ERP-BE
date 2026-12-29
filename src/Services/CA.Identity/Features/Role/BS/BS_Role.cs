using CA.DAL;
using CA.Identity.Infrastructure;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.Identity.Features.Role;

/// <summary>Business rules for roles.</summary>
public static partial class BS_Role
{
    /// <summary>CRUD hooks for roles.</summary>
    public static readonly CrudHooks<RoleDto> Hooks = new()
    {
        Validate = Validate,
        BeforeDelete = BeforeDelete,
        AfterSave = AfterSave,
        AfterDelete = AfterDelete
    };

    /// <summary>Validates a role before saving.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null when valid.</returns>
    public static string? Validate(CrudSaveContext<RoleDto> save)
    {
        if (string.IsNullOrWhiteSpace(save.Item.Code)) return "Code is required.";
        if (string.IsNullOrWhiteSpace(save.Item.Name)) return "Name is required.";
        if (!save.IsCreate && save.Original is { IsSystem: true } && !string.Equals(save.Original.Code, save.Item.Code, StringComparison.Ordinal))
        {
            return "Cannot change the code of a system role.";
        }

        var exists = save.Context.Db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1) FROM dbo.tbl_ID_Role
            WHERE TenantId = @TenantId AND Code = @Code AND IsDeleted = 0 AND Id <> @Id
            """,
            new { save.Context.Db.TenantId, save.Item.Code, save.Item.Id },
            save.Context.CancellationToken,
            role: DbRole.ReadOnly).GetAwaiter().GetResult();
        return exists > 0 ? "Code already exists." : null;
    }

    /// <summary>Blocks deletion of system roles.</summary>
    /// <param name="delete">Delete context.</param>
    /// <returns>A task that completes when the check finishes.</returns>
    public static async AsyncTask BeforeDelete(CrudDeleteContext delete)
    {
        var system = await delete.Context.Db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1) FROM dbo.tbl_ID_Role
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsSystem = 1 AND Id IN @Ids
            """,
            new { delete.Context.Db.TenantId, delete.Ids },
            delete.Context.CancellationToken);
        if (system > 0) throw new CrudException("Cannot delete system role.", 400);
    }

    /// <summary>Invalidates permission cache after a role save.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask AfterSave(CrudSaveContext<RoleDto> save)
    {
        save.Context.Db.InvalidatePermissionCache();
        return AsyncTask.CompletedTask;
    }

    /// <summary>Invalidates permission cache after a role delete.</summary>
    /// <param name="delete">Delete context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask AfterDelete(CrudDeleteContext delete)
    {
        delete.Context.Db.InvalidatePermissionCache();
        return AsyncTask.CompletedTask;
    }
}

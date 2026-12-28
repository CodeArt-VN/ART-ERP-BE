using CA.DAL;
using CA.PM.Features.Workspace;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.PM.Features.Space;

/// <summary>Business rules for spaces.</summary>
public static partial class BS_Space
{
    /// <summary>CRUD hooks for spaces.</summary>
    public static readonly CrudHooks<SpaceDto> Hooks = new()
    {
        BeforeSave = BeforeSave,
        Validate = Validate
    };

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
}

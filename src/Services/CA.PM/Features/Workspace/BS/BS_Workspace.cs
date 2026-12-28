using CA.DAL;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.PM.Features.Workspace;

/// <summary>Business rules for workspaces.</summary>
public static partial class BS_Workspace
{
    /// <summary>CRUD hooks for workspaces.</summary>
    public static readonly CrudHooks<WorkspaceDto> Hooks = new()
    {
        BeforeSave = BeforeSave,
        Validate = Validate
    };

    /// <summary>Validates a workspace before saving.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null when valid.</returns>
    public static string? Validate(CrudSaveContext<WorkspaceDto> save)
    {
        if ((save.IsCreate || save.Changes.Has(nameof(WorkspaceDto.IDBranch))) && save.Item.IDBranch <= 0)
        {
            return "IDBranch must be positive.";
        }

        if (string.IsNullOrWhiteSpace(save.Item.Code))
        {
            return "Code is required.";
        }

        if (string.IsNullOrWhiteSpace(save.Item.Name))
        {
            return "Name is required.";
        }

        return null;
    }

    /// <summary>Fills defaults for new workspaces.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask BeforeSave(CrudSaveContext<WorkspaceDto> save)
    {
        if (!save.IsCreate) return AsyncTask.CompletedTask;

        var ws = save.Item;
        var changes = save.Changes;
        if (!changes.Has(nameof(WorkspaceDto.Code))) ws.Code = $"WS-{ws.Id}";
        return AsyncTask.CompletedTask;
    }
}

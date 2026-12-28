using CA.DAL;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.PM.Features.TaskLink;

/// <summary>Business rules for task links.</summary>
public static partial class BS_TaskLink
{
    /// <summary>CRUD hooks for task links.</summary>
    public static readonly CrudHooks<TaskLinkDto> Hooks = new()
    {
        BeforeSave = BeforeSave,
        Validate = Validate
    };

    /// <summary>Validates a task link before saving.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null when valid.</returns>
    public static string? Validate(CrudSaveContext<TaskLinkDto> save)
    {
        if (save.Item.Source <= 0)
        {
            return "Source must be positive.";
        }

        if (save.Item.Target <= 0)
        {
            return "Target must be positive.";
        }

        if (save.Item.Source == save.Item.Target)
        {
            return "Source and Target cannot be the same.";
        }

        if (string.IsNullOrWhiteSpace(save.Item.Type))
        {
            return "Type is required.";
        }

        return null;
    }

    /// <summary>Fills defaults for new task links.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask BeforeSave(CrudSaveContext<TaskLinkDto> save)
    {
        if (!save.IsCreate) return AsyncTask.CompletedTask;

        var link = save.Item;
        var changes = save.Changes;
        if (!changes.Has(nameof(TaskLinkDto.Type))) link.Type = "Predecessor";
        return AsyncTask.CompletedTask;
    }
}

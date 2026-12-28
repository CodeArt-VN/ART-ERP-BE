using CA.DAL;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.PM.Features.TaskAssignment;

/// <summary>Business rules for task assignments.</summary>
public static partial class BS_TaskAssignment
{
    /// <summary>CRUD hooks for task assignments.</summary>
    public static readonly CrudHooks<TaskAssignmentDto> Hooks = new()
    {
        BeforeSave = BeforeSave,
        Validate = Validate
    };

    /// <summary>Validates a task assignment before saving.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null when valid.</returns>
    public static string? Validate(CrudSaveContext<TaskAssignmentDto> save)
    {
        if (save.Item.IDTask <= 0)
        {
            return "IDTask must be positive.";
        }

        if (save.Item.IDPerson <= 0)
        {
            return "IDPerson must be positive.";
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

    /// <summary>Fills defaults for new task assignments.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask BeforeSave(CrudSaveContext<TaskAssignmentDto> save)
    {
        if (!save.IsCreate) return AsyncTask.CompletedTask;

        var assignment = save.Item;
        var changes = save.Changes;
        if (!changes.Has(nameof(TaskAssignmentDto.Type))) assignment.Type = "Assignee";
        return AsyncTask.CompletedTask;
    }
}

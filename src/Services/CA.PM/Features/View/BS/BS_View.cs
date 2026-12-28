using CA.DAL;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.PM.Features.View;

/// <summary>Business rules for views.</summary>
public static partial class BS_View
{
    /// <summary>CRUD hooks for views.</summary>
    public static readonly CrudHooks<ViewDto> Hooks = new()
    {
        BeforeSave = BeforeSave,
        Validate = Validate
    };

    /// <summary>Validates a view before saving.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null when valid.</returns>
    public static string? Validate(CrudSaveContext<ViewDto> save)
    {
        if (string.IsNullOrWhiteSpace(save.Item.Code))
        {
            return "Code is required.";
        }

        if (string.IsNullOrWhiteSpace(save.Item.Name))
        {
            return "Name is required.";
        }

        if (string.IsNullOrWhiteSpace(save.Item.Type))
        {
            return "Type is required.";
        }

        return null;
    }

    /// <summary>Fills defaults for new views.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask BeforeSave(CrudSaveContext<ViewDto> save)
    {
        if (!save.IsCreate) return AsyncTask.CompletedTask;

        var view = save.Item;
        var changes = save.Changes;
        if (!changes.Has(nameof(ViewDto.Type))) view.Type = "Default";
        if (!changes.Has(nameof(ViewDto.IsPrivate))) view.IsPrivate = false;
        return AsyncTask.CompletedTask;
    }
}

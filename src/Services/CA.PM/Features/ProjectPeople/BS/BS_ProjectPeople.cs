using CA.DAL;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.PM.Features.ProjectPeople;

/// <summary>Business rules for project people.</summary>
public static partial class BS_ProjectPeople
{
    /// <summary>CRUD hooks for project people.</summary>
    public static readonly CrudHooks<ProjectPeopleDto> Hooks = new()
    {
        BeforeSave = BeforeSave,
        Validate = Validate
    };

    /// <summary>Validates a project person before saving.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null when valid.</returns>
    public static string? Validate(CrudSaveContext<ProjectPeopleDto> save)
    {
        if (save.Item.IDProject <= 0)
        {
            return "IDProject must be positive.";
        }

        if (save.Item.IDStaff is not null && save.Item.IDStaff <= 0)
        {
            return "IDStaff must be positive or null.";
        }

        if (save.Item.IDContact is not null && save.Item.IDContact <= 0)
        {
            return "IDContact must be positive or null.";
        }

        if (save.Item.IDStaff is null && save.Item.IDContact is null)
        {
            return "Either IDStaff or IDContact must be provided.";
        }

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

    /// <summary>Fills defaults for new project people.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask BeforeSave(CrudSaveContext<ProjectPeopleDto> save)
    {
        if (!save.IsCreate) return AsyncTask.CompletedTask;

        var person = save.Item;
        var changes = save.Changes;
        if (!changes.Has(nameof(ProjectPeopleDto.Type))) person.Type = "Member";
        return AsyncTask.CompletedTask;
    }
}

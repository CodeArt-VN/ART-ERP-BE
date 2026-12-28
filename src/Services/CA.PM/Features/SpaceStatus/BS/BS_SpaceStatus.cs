using CA.DAL;
using CA.PM.Features.Space;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.PM.Features.SpaceStatus;

/// <summary>Business rules for space statuses.</summary>
public static partial class BS_SpaceStatus
{
    /// <summary>CRUD hooks for space statuses.</summary>
    public static readonly CrudHooks<SpaceStatusDto> Hooks = new()
    {
        BeforeSave = BeforeSave,
        Validate = Validate
    };

    /// <summary>Validates a space status before saving.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null when valid.</returns>
    public static string? Validate(CrudSaveContext<SpaceStatusDto> save)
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

        if (save.Item.IDSpace is int spaceId && spaceId > 0)
        {
            var space = save.Context.Db.GetByIdAsync<SpaceDto>(spaceId, cancellationToken: save.Context.CancellationToken).GetAwaiter().GetResult();
            if (space is null)
            {
                return $"Space with Id {spaceId} not found.";
            }
        }

        return null;
    }

    /// <summary>Fills defaults for new space statuses.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask BeforeSave(CrudSaveContext<SpaceStatusDto> save)
    {
        if (!save.IsCreate) return AsyncTask.CompletedTask;

        var status = save.Item;
        var changes = save.Changes;
        if (!changes.Has(nameof(SpaceStatusDto.Type))) status.Type = "Open";
        return AsyncTask.CompletedTask;
    }
}

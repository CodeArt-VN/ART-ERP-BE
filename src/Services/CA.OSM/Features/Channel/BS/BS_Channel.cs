using CA.DAL;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Channel;

/// <summary>Business rules for delivery channels.</summary>
public static partial class BS_Channel
{
    /// <summary>CRUD hooks for channels.</summary>
    public static readonly CrudHooks<ChannelDto> Hooks = new()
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

    /// <summary>Checks access, normalizes the code and fills defaults.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A task that completes when checks pass.</returns>
    public static async Task BeforeSave(CrudSaveContext<ChannelDto> save)
    {
        OsmAccess.RequireAdmin(save.Context);
        var item = save.Item;
        if (save.IsCreate)
        {
            if (!save.Changes.Has(nameof(ChannelDto.MaxConcurrency))) item.MaxConcurrency = 10;
            if (!save.Changes.Has(nameof(ChannelDto.RateLimitPerSec))) item.RateLimitPerSec = 100;
        }

        item.Code = Channels.Normalize(item.Code);
        var duplicate = await save.Context.Db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.tbl_OSM_Channel WHERE Code = @Code AND IsDeleted = 0 AND Id <> @Id",
            new { Code = SqlHelpers.Ansi(item.Code, 30), item.Id }, save.Context.CancellationToken);
        if (duplicate > 0) throw new CrudException($"Channel '{item.Code}' already exists.", StatusCodes.Status409Conflict);
    }

    /// <summary>Validates a channel.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(CrudSaveContext<ChannelDto> save)
    {
        var item = save.Item;
        if (!Channels.All.Contains(item.Code)) return "Code must be one of INAPP, PUSH, EMAIL, SMS, WEBHOOK.";
        if (string.IsNullOrWhiteSpace(item.Name)) return "Name is required.";
        if (item.MaxConcurrency is < 1 or > 256) return "MaxConcurrency must be between 1 and 256.";
        if (item.RateLimitPerSec < 1) return "RateLimitPerSec must be positive.";
        return null;
    }

    private static Task Invalidate(CrudContext context)
    {
        context.Db.InvalidateCache(SqlHelpers.ChannelCacheKey);
        return Task.CompletedTask;
    }
}

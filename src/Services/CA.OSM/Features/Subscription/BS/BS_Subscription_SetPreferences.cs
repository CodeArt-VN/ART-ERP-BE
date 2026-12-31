using CA.DAL;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Subscription;

public static partial class BS_Subscription
{
    /// <summary>Sets category and channel preferences of the user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User id.</param>
    /// <param name="request">Changes.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static async Task<string?> SetPreferences(IDataAccess db, string userId, SetPreferencesRequest request, CancellationToken ct)
    {
        var items = request.Items ?? [];
        var lang = request.PreferredLang?.Trim().ToLowerInvariant();
        if (items.Count == 0 && lang is null) return "Nothing to update.";
        if (items.Count > 500) return "At most 500 preferences can be set at once.";
        if (lang is not null && !IsLang(lang)) return "PreferredLang is invalid.";

        var categories = (await db.GetCategoriesAsync(ct)).Select(c => c.Id).ToHashSet();
        var normalized = new Dictionary<(int, string), bool>();
        foreach (var item in items)
        {
            if (item is null) return "Preference is required.";
            var channel = Channels.Normalize(item.ChannelCode);
            if (!Channels.All.Contains(channel)) return $"Unknown channel '{item.ChannelCode}'.";
            if (!categories.Contains(item.IDCategory)) return $"Category {item.IDCategory} was not found.";
            normalized[(item.IDCategory, channel)] = item.IsEnabled;
        }

        await UseDb.InTransactionAsync(db, async () =>
        {
            var subscriber = await EnsureAsync(db, userId, ct);
            if (lang is not null)
            {
                await db.ExecuteAsync(
                    "UPDATE dbo.tbl_OSM_Subscriber SET PreferredLang = @Lang, ModifiedDate = SYSUTCDATETIME() WHERE Id = @Id",
                    new { Id = subscriber, Lang = SqlHelpers.Ansi(lang, 10) }, ct);
            }

            var now = DateTime.UtcNow;
            var rows = normalized.Select(p => new DetailRow
            {
                SubscriberId = subscriber,
                IDCategory = p.Key.Item1,
                ChannelCode = p.Key.Item2,
                IsEnabled = p.Value,
                ModifiedDate = now
            }).ToList();
            return await db.BulkMergeAsync(
                "dbo.tbl_OSM_SubscriberPref", rows,
                ["SubscriberId", "IDCategory", "ChannelCode"], ["IsEnabled", "ModifiedDate"], cancellationToken: ct);
        }, ct);
        return null;
    }

    private sealed class DetailRow
    {
        public long SubscriberId { get; set; }
        public int IDCategory { get; set; }
        public string ChannelCode { get; set; } = string.Empty;
        public bool IsEnabled { get; set; }
        public DateTime ModifiedDate { get; set; }
    }
}

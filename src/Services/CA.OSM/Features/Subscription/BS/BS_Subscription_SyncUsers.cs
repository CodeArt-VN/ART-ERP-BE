using CA.DAL;

namespace CA.OSM.Features.Subscription;

public static partial class BS_Subscription
{
    /// <summary>Upserts contact snapshots of users sent by another service.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="request">Snapshots.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Rows written, or an error message.</returns>
    public static async Task<(int Affected, string? Error)> SyncUsers(IDataAccess db, SyncUsersRequest request, CancellationToken ct)
    {
        var users = request.Users ?? [];
        if (users.Count is 0 or > 10000) return (0, "Users must contain 1-10000 items.");

        var now = DateTime.UtcNow;
        var rows = new Dictionary<string, SnapshotRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in users)
        {
            var id = u?.IDUser?.Trim();
            if (u is null || string.IsNullOrEmpty(id) || id.Length > 128) return (0, "Each IDUser must be 1-128 characters.");
            var email = string.IsNullOrWhiteSpace(u.Email) ? null : u.Email.Trim();
            var phone = string.IsNullOrWhiteSpace(u.Phone) ? null : u.Phone.Trim();
            var lang = string.IsNullOrWhiteSpace(u.PreferredLang) ? "vi" : u.PreferredLang.Trim().ToLowerInvariant();
            if (email?.Length > 256) return (0, $"Email of {id} is too long.");
            if (phone is not null && (phone.Length > 32 || !phone.All(char.IsAscii))) return (0, $"Phone of {id} is invalid.");
            if (!IsLang(lang)) return (0, $"PreferredLang of {id} is invalid.");
            rows[id] = new SnapshotRow { UserKey = id, Email = email, Phone = phone, PreferredLang = lang, IsDisabled = u.IsDisabled, ModifiedDate = now };
        }

        var affected = await db.BulkMergeAsync(
            "dbo.tbl_OSM_Subscriber", rows.Values.ToList(),
            ["UserKey", "IsDeleted"], ["Email", "Phone", "PreferredLang", "IsDisabled", "ModifiedDate"], cancellationToken: ct);
        return (affected, null);
    }

    private sealed class SnapshotRow
    {
        public string UserKey { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? Phone { get; set; }
        public string PreferredLang { get; set; } = "vi";
        public bool IsDisabled { get; set; }
        public bool IsDeleted { get; set; }
        public DateTime? ModifiedDate { get; set; }
    }
}

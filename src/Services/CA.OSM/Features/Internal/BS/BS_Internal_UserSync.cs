using CA.DAL;
using CA.OSM.Contracts;
using CA.OSM.Features.Subscription;

namespace CA.OSM.Features.Internal;

public static partial class BS_Internal
{
    /// <summary>Upserts subscriber snapshots received over S2S.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="users">User snapshots.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Rows written, or an error message.</returns>
    public static Task<(int Affected, string? Error)> UserSync(IDataAccess db, IReadOnlyList<UserSyncEvent>? users, CancellationToken ct)
    {
        var snapshots = (users ?? []).Select(u => new UserSnapshot(u.IDUser, u.Email, u.Phone, u.PreferredLang, u.IsDisabled)).ToList();
        return Subscription.BS_Subscription.SyncUsers(db, new SyncUsersRequest(snapshots), ct);
    }
}

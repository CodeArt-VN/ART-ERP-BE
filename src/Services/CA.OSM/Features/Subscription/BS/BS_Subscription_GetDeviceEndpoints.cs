using CA.DAL;

namespace CA.OSM.Features.Subscription;

public static partial class BS_Subscription
{
    /// <summary>Loads active device endpoints of one user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userKey">User key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Active devices, or an error message.</returns>
    public static async Task<(DeviceDispatchPage? Page, string? Error)> GetDeviceEndpoints(IDataAccess db, string? userKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userKey)) return (null, "userKey is required.");
        var items = await db.QueryAsync<DeviceDispatchRow>(
            """
            SELECT d.Id, d.Platform, d.Token
            FROM dbo.tbl_OSM_DeviceEndpoint d
            INNER JOIN dbo.tbl_OSM_Subscriber s ON s.Id = d.SubscriberId
            WHERE s.UserKey = @UserKey AND s.IsDeleted = 0 AND s.IsDisabled = 0 AND d.IsActive = 1
            ORDER BY d.Id
            """,
            new { UserKey = userKey.Trim() },
            ct,
            role: DbRole.ReadOnly);
        return (new DeviceDispatchPage(items), null);
    }
}

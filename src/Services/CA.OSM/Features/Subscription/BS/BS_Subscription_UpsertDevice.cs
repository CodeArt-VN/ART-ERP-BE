using CA.DAL;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Subscription;

public static partial class BS_Subscription
{
    /// <summary>Registers or revokes a push token of the user, keyed by its SHA-256 hash.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User id.</param>
    /// <param name="request">Device data.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The device, or an error message.</returns>
    public static async Task<(DeviceResponse? Device, string? Error)> UpsertDevice(IDataAccess db, string userId, UpsertDeviceRequest request, CancellationToken ct)
    {
        var platform = request.Platform?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!Platforms.All.Contains(platform)) return (null, "Platform must be IOS, ANDROID or WEB.");
        var token = request.Token?.Trim() ?? string.Empty;
        if (token.Length is 0 or > 512) return (null, "Token is required (max 512).");
        var hash = SqlHelpers.HashToken(token);

        return await UseDb.InTransactionAsync<(DeviceResponse?, string?)>(db, async () =>
        {
            var subscriber = await EnsureAsync(db, userId, ct);
            if (!request.IsActive)
            {
                var revoked = await db.ExecuteScalarAsync<long?>(
                    """
                    UPDATE dbo.tbl_OSM_DeviceEndpoint SET IsActive = 0, RevokedAt = SYSUTCDATETIME()
                    OUTPUT INSERTED.Id
                    WHERE TokenHash = @Hash AND SubscriberId = @Subscriber
                    """,
                    new { Hash = hash, Subscriber = subscriber }, ct);
                return revoked is long r ? (new DeviceResponse(r, platform, false), null) : (null, "Device was not found.");
            }

            var id = await db.ExecuteScalarAsync<long>(
                """
                MERGE dbo.tbl_OSM_DeviceEndpoint WITH (HOLDLOCK) AS t
                USING (SELECT @Hash AS TokenHash) AS s ON t.TokenHash = s.TokenHash
                WHEN MATCHED THEN UPDATE SET SubscriberId = @Subscriber, Platform = @Platform, Token = @Token,
                    IsActive = 1, LastSeenAt = SYSUTCDATETIME(), RevokedAt = NULL
                WHEN NOT MATCHED THEN INSERT (SubscriberId, Platform, TokenHash, Token)
                    VALUES (@Subscriber, @Platform, @Hash, @Token)
                OUTPUT INSERTED.Id;
                """,
                new { Hash = hash, Subscriber = subscriber, Platform = SqlHelpers.Ansi(platform, 20), Token = token }, ct);
            return (new DeviceResponse(id, platform, true), null);
        }, ct);
    }
}

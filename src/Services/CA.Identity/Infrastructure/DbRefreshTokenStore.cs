using System.Security.Cryptography;
using System.Text;
using CA.DAL;

namespace CA.Identity.Infrastructure;

/// <summary>Persists hashed refresh tokens in <c>dbo.tbl_ID_RefreshToken</c> through DAL.</summary>
public sealed class DbRefreshTokenStore : IRefreshTokenStore
{
    private readonly IDataAccess _db;

    /// <summary>Creates the store.</summary>
    /// <param name="db">Tenant-scoped data access.</param>
    public DbRefreshTokenStore(IDataAccess db)
    {
        _db = db;
    }

    /// <inheritdoc />
    public string Issue(string userId, string userName, TimeSpan lifetime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        _db.ExecuteAsync(
            """
            INSERT INTO dbo.tbl_ID_RefreshToken
                (UserId, SessionId, TokenHash, SecurityStamp, Amr, Acr, AuthTimeUtc, ExpiresAtUtc)
            VALUES
                (@UserId, @SessionId, @TokenHash, N'', N'pwd', N'urn:art-erp:acr:1fa', SYSUTCDATETIME(), DATEADD(second, @Seconds, SYSUTCDATETIME()))
            """,
            new
            {
                UserId = userId,
                SessionId = Guid.NewGuid().ToString("N"),
                TokenHash = Hash(raw),
                Seconds = Math.Max(1, (int)lifetime.TotalSeconds)
            }).GetAwaiter().GetResult();
        return raw;
    }

    /// <inheritdoc />
    public bool TryRedeem(string refreshToken, out RefreshTokenRecord record)
    {
        record = null!;
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return false;
        }

        var hash = Hash(refreshToken);
        var row = _db.QueryFirstOrDefaultAsync<StoredRefresh>(
            """
            SELECT UserId, ExpiresAtUtc, ConsumedAtUtc, RevokedAtUtc
            FROM dbo.tbl_ID_RefreshToken
            WHERE TokenHash = @Hash
            """,
            new { Hash = hash },
            role: DbRole.Primary).GetAwaiter().GetResult();

        if (row is null || row.RevokedAtUtc is not null || row.ConsumedAtUtc is not null || row.ExpiresAtUtc <= DateTime.UtcNow)
        {
            return false;
        }

        var updated = _db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_RefreshToken
            SET ConsumedAtUtc = SYSUTCDATETIME()
            WHERE TokenHash = @Hash AND ConsumedAtUtc IS NULL AND RevokedAtUtc IS NULL
            """,
            new { Hash = hash }).GetAwaiter().GetResult();
        if (updated != 1)
        {
            return false;
        }

        record = new RefreshTokenRecord
        {
            UserId = row.UserId,
            UserName = string.Empty,
            ExpiresAt = new DateTimeOffset(DateTime.SpecifyKind(row.ExpiresAtUtc, DateTimeKind.Utc))
        };
        return true;
    }

    /// <inheritdoc />
    public void Revoke(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        _db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_RefreshToken
            SET RevokedAtUtc = SYSUTCDATETIME()
            WHERE TokenHash = @Hash AND RevokedAtUtc IS NULL
            """,
            new { Hash = Hash(refreshToken) }).GetAwaiter().GetResult();
    }

    /// <inheritdoc />
    public void RevokeAllForUser(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        _db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_RefreshToken
            SET RevokedAtUtc = SYSUTCDATETIME()
            WHERE UserId = @UserId AND RevokedAtUtc IS NULL
            """,
            new { UserId = userId }).GetAwaiter().GetResult();
    }

    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private sealed class StoredRefresh
    {
        public string UserId { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
        public DateTime? ConsumedAtUtc { get; set; }
        public DateTime? RevokedAtUtc { get; set; }
    }
}

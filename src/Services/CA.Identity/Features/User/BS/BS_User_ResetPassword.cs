using CA.DAL;
using CA.Identity.Auth;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.User;

public static partial class BS_User
{
    /// <summary>Resets a user password as an administrator.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="policy">Password policy.</param>
    /// <param name="userId">User identifier.</param>
    /// <param name="password">New password.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static async Task<string?> ResetPassword(IDataAccess db, PasswordPolicy policy, string userId, string? password, CancellationToken ct)
    {
        var errors = policy.Validate(password);
        if (errors.Count > 0) return string.Join(" ", errors);
        if (await Get(db, userId, ct) is null) return "User was not found.";

        await using var tx = await db.BeginTransactionAsync(ct);
        await db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_User
            SET PasswordHash = @PasswordHash, MustChangePassword = 1, SecurityStamp = @Stamp, ModifiedDate = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0
            """,
            new { db.TenantId, Id = userId, PasswordHash = PasswordHasher.Hash(password!), Stamp = Guid.NewGuid().ToString("N") }, ct);
        await db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_RefreshToken SET RevokedAtUtc = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND UserId = @Id AND RevokedAtUtc IS NULL
            """,
            new { db.TenantId, Id = userId }, ct);
        await tx.CommitAsync(ct);
        db.InvalidatePermissionCache(userId);
        return null;
    }
}

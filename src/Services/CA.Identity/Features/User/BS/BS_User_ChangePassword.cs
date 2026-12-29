using CA.DAL;
using CA.Identity.Auth;

namespace CA.Identity.Features.User;

public static partial class BS_User
{
    /// <summary>Changes the password of the signed-in user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="policy">Password policy.</param>
    /// <param name="userId">Signed-in user identifier.</param>
    /// <param name="oldPassword">Current password.</param>
    /// <param name="newPassword">Replacement password.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static async Task<string?> ChangePassword(
        IDataAccess db, PasswordPolicy policy, string userId, string? oldPassword, string? newPassword, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(oldPassword)) return "OldPassword is required.";
        var errors = policy.Validate(newPassword);
        if (errors.Count > 0) return string.Join(" ", errors);

        var hash = await db.ExecuteScalarAsync<string>(
            "SELECT PasswordHash FROM dbo.tbl_ID_User WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0",
            new { db.TenantId, Id = userId }, ct);
        if (!PasswordHasher.Verify(oldPassword, hash)) return "OldPassword is invalid.";

        await using var tx = await db.BeginTransactionAsync(ct);
        await db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_User
            SET PasswordHash = @PasswordHash, MustChangePassword = 0, SecurityStamp = @Stamp, ModifiedDate = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0
            """,
            new { db.TenantId, Id = userId, PasswordHash = PasswordHasher.Hash(newPassword!), Stamp = Guid.NewGuid().ToString("N") }, ct);
        await db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_RefreshToken SET RevokedAtUtc = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND UserId = @Id AND RevokedAtUtc IS NULL
            """,
            new { db.TenantId, Id = userId }, ct);
        await tx.CommitAsync(ct);
        return null;
    }
}

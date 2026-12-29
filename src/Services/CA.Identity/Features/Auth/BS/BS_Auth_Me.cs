using CA.DAL;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.Auth;

/// <summary>Loads the signed-in user with roles and permissions.</summary>
public static partial class BS_Auth
{
    /// <summary>Returns the current user profile.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">Signed-in user identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The profile, or null when the user is missing.</returns>
    public static async Task<MeResponse?> Me(IDataAccess db, string userId, CancellationToken ct)
    {
        var user = await db.QueryFirstOrDefaultAsync<MeUser>(
            """
            SELECT Id, UserName, Email, FullName
            FROM dbo.tbl_ID_User
            WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0 AND IsActive = 1
            """,
            new { db.TenantId, Id = userId }, ct, role: DbRole.ReadOnly);
        if (user is null) return null;

        var grants = await db.QueryCachedAsync<MeGrant>(
            SqlHelpers.PermissionCachePrefix + userId,
            """
            SELECT r.Code AS RoleCode, p.Code AS PermissionCode
            FROM dbo.tbl_ID_UserRole ur
            INNER JOIN dbo.tbl_ID_Role r
                ON r.TenantId = ur.TenantId AND r.Id = ur.RoleId AND r.IsDeleted = 0
            LEFT JOIN dbo.tbl_ID_RolePermission rp
                ON rp.TenantId = ur.TenantId AND rp.RoleId = r.Id AND rp.IsDeleted = 0
            LEFT JOIN dbo.tbl_ID_Permission p
                ON p.TenantId = ur.TenantId AND p.Id = rp.PermissionId AND p.IsDeleted = 0
            WHERE ur.TenantId = @TenantId AND ur.UserId = @UserId AND ur.IsDeleted = 0
            """,
            new { db.TenantId, UserId = userId },
            role: DbRole.ReadOnly,
            cancellationToken: ct);

        var roles = grants.Select(g => g.RoleCode).Where(c => !string.IsNullOrEmpty(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var permissions = grants.Select(g => g.PermissionCode).OfType<string>().Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return new MeResponse(user.Id, user.UserName, user.Email, user.FullName, roles, permissions);
    }

    private sealed class MeUser
    {
        public string Id { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? FullName { get; set; }
    }

    private sealed class MeGrant
    {
        public string RoleCode { get; set; } = string.Empty;
        public string? PermissionCode { get; set; }
    }
}

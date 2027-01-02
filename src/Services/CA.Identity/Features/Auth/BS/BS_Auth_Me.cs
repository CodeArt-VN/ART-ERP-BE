using CA.DAL;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.Auth;

/// <summary>Loads the signed-in user with roles.</summary>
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
            WHERE Id = @Id AND IsDeleted = 0 AND IsActive = 1
            """,
            new { Id = userId }, ct, role: DbRole.ReadOnly);
        if (user is null) return null;

        var roles = await db.QueryAsync<string>(
            """
            SELECT DISTINCT r.Code
            FROM dbo.tbl_ID_UserRole ur
            INNER JOIN dbo.tbl_ID_Role r
                ON r.Id = ur.RoleId AND r.IsDeleted = 0
            WHERE ur.UserId = @UserId AND ur.IsDeleted = 0
            """,
            new { UserId = userId },
            cancellationToken: ct,
            role: DbRole.ReadOnly);

        var roleCodes = roles.Where(c => !string.IsNullOrEmpty(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return new MeResponse(user.Id, user.UserName, user.Email, user.FullName, roleCodes);
    }

    private sealed class MeUser
    {
        public string Id { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? FullName { get; set; }
    }
}

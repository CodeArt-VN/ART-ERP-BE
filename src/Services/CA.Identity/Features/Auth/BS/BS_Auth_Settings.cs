using CA.DAL;

namespace CA.Identity.Features.Auth;

/// <summary>Loads SYS_UserSetting rows for the signed-in user.</summary>
public static partial class BS_Auth
{
    /// <summary>Returns active settings for one user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">Signed-in user identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The setting rows.</returns>
    public static Task<IReadOnlyList<UserSettingDto>> Settings(IDataAccess db, string userId, CancellationToken ct)
        => db.QueryAsync<UserSettingDto>(
            """
            SELECT Id, Code, Value, Email
            FROM dbo.tbl_SYS_UserSetting
            WHERE IsDeleted = 0 AND CONVERT(nvarchar(36), IDUser) = @UserId
            """,
            param: new { UserId = userId },
            cancellationToken: ct,
            role: DbRole.ReadOnly);
}

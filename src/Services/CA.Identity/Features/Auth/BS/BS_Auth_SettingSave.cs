using CA.DAL;

namespace CA.Identity.Features.Auth;

/// <summary>Saves one SYS_UserSetting row for the signed-in user.</summary>
public static partial class BS_Auth
{
    /// <summary>Inserts or updates a setting owned by the signed-in user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">Signed-in user identifier.</param>
    /// <param name="request">Setting payload.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The saved setting.</returns>
    public static async Task<UserSettingDto> SaveSetting(IDataAccess db, string userId, SaveUserSettingRequest request, CancellationToken ct)
    {
        var existing = await db.QueryFirstOrDefaultAsync<UserSettingDto>(
            """
            SELECT TOP 1 Id, Code, Value, Email
            FROM dbo.tbl_SYS_UserSetting
            WHERE IsDeleted = 0 AND CONVERT(nvarchar(36), IDUser) = @UserId AND Code = @Code
            """,
            param: new { UserId = userId, request.Code },
            cancellationToken: ct,
            role: DbRole.Primary);

        if (existing is not null)
        {
            await db.ExecuteAsync(
                """
                UPDATE dbo.tbl_SYS_UserSetting
                SET Value = @Value, ModifiedDate = SYSUTCDATETIME()
                WHERE Id = @Id
                """,
                param: new { existing.Id, request.Value },
                cancellationToken: ct);
            existing.Value = request.Value;
            return existing;
        }

        var id = await db.QueryFirstOrDefaultAsync<int>(
            """
            INSERT INTO dbo.tbl_SYS_UserSetting (IDUser, Code, Value, IsDisabled, IsDeleted, CreatedDate, ModifiedDate)
            OUTPUT INSERTED.Id
            VALUES (@UserId, @Code, @Value, 0, 0, SYSUTCDATETIME(), SYSUTCDATETIME())
            """,
            param: new { UserId = userId, request.Code, request.Value },
            cancellationToken: ct,
            role: DbRole.Primary);

        return new UserSettingDto
        {
            Id = id,
            Code = request.Code,
            Value = request.Value
        };
    }
}

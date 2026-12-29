using CA.DAL;
using CA.Identity.Auth;
using CA.Identity.Contracts;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.User;

/// <summary>Business rules for users. CRUD uses DAL because <c>Id</c> is nvarchar(128).</summary>
public static partial class BS_User
{
    private const string SelectColumns = """
        Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PhoneNumber, FullName,
        MustChangePassword, IsActive, IsSuperAdmin, MfaRequired, LastLoginAtUtc, IsDisabled, IsDeleted,
        CreatedBy, CreatedDate, ModifiedBy, ModifiedDate
        """;

    /// <summary>Lists users of the current tenant.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Matching users.</returns>
    public static Task<IReadOnlyList<UserDto>> List(IDataAccess db, CancellationToken ct)
        => db.QueryAsync<UserDto>(
            $"""
            SELECT {SelectColumns}
            FROM dbo.tbl_ID_User
            WHERE TenantId = @TenantId AND IsDeleted = 0
            ORDER BY UserName
            """,
            new { db.TenantId }, ct, role: DbRole.ReadOnly);

    /// <summary>Gets one user of the current tenant.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="id">User identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The user, or null.</returns>
    public static Task<UserDto?> Get(IDataAccess db, string id, CancellationToken ct)
        => db.QueryFirstOrDefaultAsync<UserDto>(
            $"""
            SELECT {SelectColumns}
            FROM dbo.tbl_ID_User
            WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0
            """,
            new { db.TenantId, Id = id }, ct, role: DbRole.ReadOnly);

    /// <summary>Creates a user. Returns an error message, or the created row.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="policy">Password policy.</param>
    /// <param name="request">Create payload.</param>
    /// <param name="actor">Current user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error and created user.</returns>
    public static async Task<(string? Error, UserDto? User)> Create(
        IDataAccess db, PasswordPolicy policy, UserWriteRequest request, string actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.UserName)) return ("UserName is required.", null);
        if (string.IsNullOrWhiteSpace(request.Email)) return ("Email is required.", null);
        var passwordErrors = policy.Validate(request.Password);
        if (passwordErrors.Count > 0) return (string.Join(" ", passwordErrors), null);

        var id = string.IsNullOrWhiteSpace(request.Id) ? Guid.NewGuid().ToString("N") : request.Id.Trim();
        if (id.Length > 128) return ("Id is invalid.", null);
        var userName = request.UserName.Trim();
        var email = request.Email.Trim();
        var normalizedUser = userName.ToUpperInvariant();
        var normalizedEmail = email.ToUpperInvariant();

        var clash = await db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1) FROM dbo.tbl_ID_User
            WHERE TenantId = @TenantId AND IsDeleted = 0
              AND (NormalizedUserName = @NormalizedUser OR NormalizedEmail = @NormalizedEmail OR Id = @Id)
            """,
            new { db.TenantId, NormalizedUser = normalizedUser, NormalizedEmail = normalizedEmail, Id = id }, ct, role: DbRole.ReadOnly);
        if (clash > 0) return ("UserName, Email, or Id already exists.", null);

        await using var tx = await db.BeginTransactionAsync(ct);
        await db.ExecuteAsync(
            """
            INSERT INTO dbo.tbl_ID_User
                (TenantId, Id, UserName, NormalizedUserName, Email, NormalizedEmail, PhoneNumber, FullName,
                 PasswordHash, SecurityStamp, MustChangePassword, IsActive, MfaRequired, CreatedBy, ModifiedBy, IsDeleted, IsDisabled)
            VALUES
                (@TenantId, @Id, @UserName, @NormalizedUserName, @Email, @NormalizedEmail, @PhoneNumber, @FullName,
                 @PasswordHash, @SecurityStamp, 0, @IsActive, @MfaRequired, @Actor, @Actor, 0, @IsDisabled)
            """,
            new
            {
                db.TenantId,
                Id = id,
                UserName = userName,
                NormalizedUserName = normalizedUser,
                Email = email,
                NormalizedEmail = normalizedEmail,
                PhoneNumber = request.PhoneNumber?.Trim(),
                FullName = request.FullName?.Trim(),
                PasswordHash = PasswordHasher.Hash(request.Password!),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                IsActive = request.IsActive ?? true,
                MfaRequired = request.MfaRequired ?? false,
                Actor = actor,
                IsDisabled = request.IsActive == false
            }, ct);
        await db.WriteOutboxEventAsync(UserCreatedEvent.EventType, new UserCreatedEvent(db.TenantId, id, userName, email, DateTime.UtcNow), ct);
        await tx.CommitAsync(ct);
        return (null, await Get(db, id, ct));
    }

    /// <summary>Updates a user. Returns an error message, or success.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="id">User identifier.</param>
    /// <param name="request">Update payload.</param>
    /// <param name="actor">Current user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static async Task<string?> Update(IDataAccess db, string id, UserWriteRequest request, string actor, CancellationToken ct)
    {
        var current = await Get(db, id, ct);
        if (current is null) return "User was not found.";

        var userName = string.IsNullOrWhiteSpace(request.UserName) ? current.UserName : request.UserName.Trim();
        var email = request.Email is null ? current.Email : request.Email.Trim();
        var normalizedUser = userName.ToUpperInvariant();
        var normalizedEmail = string.IsNullOrWhiteSpace(email) ? null : email.ToUpperInvariant();

        var clash = await db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1) FROM dbo.tbl_ID_User
            WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id <> @Id
              AND (NormalizedUserName = @NormalizedUser OR (@NormalizedEmail IS NOT NULL AND NormalizedEmail = @NormalizedEmail))
            """,
            new { db.TenantId, Id = id, NormalizedUser = normalizedUser, NormalizedEmail = normalizedEmail }, ct, role: DbRole.ReadOnly);
        if (clash > 0) return "UserName or Email already exists.";

        var isActive = request.IsActive ?? current.IsActive;
        await using var tx = await db.BeginTransactionAsync(ct);
        await db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_User
            SET UserName = @UserName, NormalizedUserName = @NormalizedUserName, Email = @Email, NormalizedEmail = @NormalizedEmail,
                PhoneNumber = @PhoneNumber, FullName = @FullName, IsActive = @IsActive, IsDisabled = @IsDisabled,
                MfaRequired = @MfaRequired, ModifiedBy = @Actor, ModifiedDate = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0
            """,
            new
            {
                db.TenantId,
                Id = id,
                UserName = userName,
                NormalizedUserName = normalizedUser,
                Email = email,
                NormalizedEmail = normalizedEmail,
                PhoneNumber = request.PhoneNumber ?? current.PhoneNumber,
                FullName = request.FullName ?? current.FullName,
                IsActive = isActive,
                IsDisabled = !isActive,
                MfaRequired = request.MfaRequired ?? current.MfaRequired,
                Actor = actor
            }, ct);
        await db.WriteOutboxEventAsync(UserUpdatedEvent.EventType, new UserUpdatedEvent(db.TenantId, id, userName, email, DateTime.UtcNow), ct);
        if (!isActive)
        {
            await db.WriteOutboxEventAsync(UserDisabledEvent.EventType, new UserDisabledEvent(db.TenantId, id, DateTime.UtcNow), ct);
            db.InvalidatePermissionCache(id);
        }

        await tx.CommitAsync(ct);
        return null;
    }

    /// <summary>Soft-deletes a user and revokes refresh tokens.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="id">User identifier.</param>
    /// <param name="actorId">Current user identifier.</param>
    /// <param name="actor">Current user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static async Task<string?> Delete(IDataAccess db, string id, string? actorId, string actor, CancellationToken ct)
    {
        var current = await Get(db, id, ct);
        if (current is null) return "User was not found.";
        if (current.IsSuperAdmin) return "Cannot delete a system user.";
        if (string.Equals(id, actorId, StringComparison.Ordinal)) return "Cannot delete the signed-in user.";

        await using var tx = await db.BeginTransactionAsync(ct);
        await db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_User
            SET IsDeleted = 1, IsActive = 0, IsDisabled = 1, ModifiedBy = @Actor, ModifiedDate = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0
            """,
            new { db.TenantId, Id = id, Actor = actor }, ct);
        await db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_RefreshToken
            SET RevokedAtUtc = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND UserId = @Id AND RevokedAtUtc IS NULL
            """,
            new { db.TenantId, Id = id }, ct);
        await db.WriteOutboxEventAsync(UserDisabledEvent.EventType, new UserDisabledEvent(db.TenantId, id, DateTime.UtcNow), ct);
        await tx.CommitAsync(ct);
        db.InvalidatePermissionCache(id);
        return null;
    }
}

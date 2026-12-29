using CA.DAL;
using CA.Identity.Contracts;
using CA.Identity.Features.Role;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.User;

public static partial class BS_User
{
    /// <summary>Replaces the roles of a user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User identifier.</param>
    /// <param name="roleIds">Role identifiers to assign.</param>
    /// <param name="actor">Current user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static async Task<string?> AssignRoles(IDataAccess db, string userId, IReadOnlyList<int> roleIds, string actor, CancellationToken ct)
    {
        if (await Get(db, userId, ct) is null) return "User was not found.";
        var ids = roleIds.Distinct().ToArray();
        if (ids.Length > 0)
        {
            var found = await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.tbl_ID_Role WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id IN @Ids",
                new { db.TenantId, Ids = ids }, ct, role: DbRole.ReadOnly);
            if (found != ids.Length) return "One or more roles were not found.";
        }

        await using var tx = await db.BeginTransactionAsync(ct);
        var existing = await db.QueryAsync<int>(
            "SELECT Id FROM dbo.tbl_ID_UserRole WHERE TenantId = @TenantId AND UserId = @UserId AND IsDeleted = 0",
            new { db.TenantId, UserId = userId }, ct);
        if (existing.Count > 0)
        {
            await db.BulkDeleteAsync("dbo.tbl_ID_UserRole", "Id", existing, cancellationToken: ct);
        }

        if (ids.Length > 0)
        {
            var now = DateTime.UtcNow;
            var rows = ids.Select(roleId => new UserRoleRow
            {
                TenantId = db.TenantId,
                UserId = userId,
                RoleId = roleId,
                CreatedBy = actor,
                CreatedDate = now,
                ModifiedBy = actor,
                ModifiedDate = now,
                IsDeleted = false,
                IsDisabled = false
            });
            await db.BulkInsertAsync("dbo.tbl_ID_UserRole", rows, columns:
            [
                "TenantId", "UserId", "RoleId", "CreatedBy", "CreatedDate", "ModifiedBy", "ModifiedDate", "IsDeleted", "IsDisabled"
            ], cancellationToken: ct);
        }

        await db.WriteOutboxEventAsync(UserRoleChangedEvent.EventType, new UserRoleChangedEvent(db.TenantId, userId, ids, DateTime.UtcNow), ct);
        await tx.CommitAsync(ct);
        db.InvalidatePermissionCache(userId);
        return null;
    }

    private sealed class UserRoleRow
    {
        public string TenantId { get; set; } = string.Empty;
        public string UserId { get; set; } = string.Empty;
        public int RoleId { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedDate { get; set; }
        public string? ModifiedBy { get; set; }
        public DateTime ModifiedDate { get; set; }
        public bool IsDeleted { get; set; }
        public bool IsDisabled { get; set; }
    }
}

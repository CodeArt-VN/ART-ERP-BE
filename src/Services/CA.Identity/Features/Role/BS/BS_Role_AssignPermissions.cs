using CA.DAL;
using CA.Identity.Contracts;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.Role;

public static partial class BS_Role
{
    /// <summary>Replaces the permissions of a role.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="roleId">Role identifier.</param>
    /// <param name="permissionIds">Permission identifiers to assign.</param>
    /// <param name="actor">Current user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static async Task<string?> AssignPermissions(IDataAccess db, int roleId, IReadOnlyList<int> permissionIds, string actor, CancellationToken ct)
    {
        var role = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.tbl_ID_Role WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0",
            new { db.TenantId, Id = roleId }, ct, role: DbRole.ReadOnly);
        if (role == 0) return "Role was not found.";

        var ids = permissionIds.Distinct().ToArray();
        if (ids.Length > 0)
        {
            var found = await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.tbl_ID_Permission WHERE TenantId = @TenantId AND IsDeleted = 0 AND Id IN @Ids",
                new { db.TenantId, Ids = ids }, ct, role: DbRole.ReadOnly);
            if (found != ids.Length) return "One or more permissions were not found.";
        }

        await using var tx = await db.BeginTransactionAsync(ct);
        var existing = await db.QueryAsync<int>(
            "SELECT Id FROM dbo.tbl_ID_RolePermission WHERE TenantId = @TenantId AND RoleId = @RoleId AND IsDeleted = 0",
            new { db.TenantId, RoleId = roleId }, ct);
        if (existing.Count > 0)
        {
            await db.BulkDeleteAsync("dbo.tbl_ID_RolePermission", "Id", existing, cancellationToken: ct);
        }

        if (ids.Length > 0)
        {
            var now = DateTime.UtcNow;
            var rows = ids.Select(permissionId => new RolePermissionRow
            {
                TenantId = db.TenantId,
                RoleId = roleId,
                PermissionId = permissionId,
                CreatedBy = actor,
                CreatedDate = now,
                ModifiedBy = actor,
                ModifiedDate = now
            });
            await db.BulkInsertAsync("dbo.tbl_ID_RolePermission", rows, columns:
            [
                "TenantId", "RoleId", "PermissionId", "CreatedBy", "CreatedDate", "ModifiedBy", "ModifiedDate", "IsDeleted", "IsDisabled"
            ], cancellationToken: ct);
        }

        await db.WriteOutboxEventAsync(
            RolePermissionChangedEvent.EventType,
            new RolePermissionChangedEvent(db.TenantId, roleId, ids, DateTime.UtcNow),
            ct);
        await tx.CommitAsync(ct);
        db.InvalidatePermissionCache();
        return null;
    }

    private sealed class RolePermissionRow
    {
        public string TenantId { get; set; } = string.Empty;
        public int RoleId { get; set; }
        public int PermissionId { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedDate { get; set; }
        public string? ModifiedBy { get; set; }
        public DateTime ModifiedDate { get; set; }
        public bool IsDeleted { get; set; }
        public bool IsDisabled { get; set; }
    }
}

using CA.DAL;
using CA.Identity.Contracts;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.RolePermission;

public static partial class BS_RolePermission
{
    /// <summary>Lists Feature grants of a role.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="roleId">Role identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Grant rows, or null when the role is missing.</returns>
    public static async Task<IReadOnlyList<FeatureGrantDto>?> ListForRole(IDataAccess db, int roleId, CancellationToken ct)
    {
        if (!await Exists(db, "SELECT COUNT(1) FROM dbo.tbl_ID_Role WHERE Id = @Id AND IsDeleted = 0", new { Id = roleId }, ct))
        {
            return null;
        }

        return await ListGrants(db, "rp.IDRole = @Id", new { Id = roleId }, ct);
    }

    /// <summary>Lists Feature grants of a job title.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="jobTitleId">Job title identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Grant rows, or null when the job title is missing.</returns>
    public static async Task<IReadOnlyList<FeatureGrantDto>?> ListForJobTitle(IDataAccess db, int jobTitleId, CancellationToken ct)
    {
        if (!await Exists(
                db,
                "SELECT COUNT(1) FROM dbo.tbl_BRA_Branch WHERE Id = @Id AND IsDeleted = 0 AND Type = N'TitlePosition'",
                new { Id = jobTitleId },
                ct))
        {
            return null;
        }

        return await ListGrants(db, "rp.IDJobTitle = @Id", new { Id = jobTitleId }, ct);
    }

    /// <summary>Lists Feature grants of a user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User identifier.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Grant rows, or null when the user is missing.</returns>
    public static async Task<IReadOnlyList<FeatureGrantDto>?> ListForUser(IDataAccess db, string userId, CancellationToken ct)
    {
        if (!await Exists(db, "SELECT COUNT(1) FROM dbo.tbl_ID_User WHERE Id = @Id AND IsDeleted = 0", new { Id = userId }, ct))
        {
            return null;
        }

        return await ListGrants(db, "rp.IDUser = @Id", new { Id = userId }, ct);
    }

    /// <summary>Replaces Feature grants of a role.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="roleId">Role identifier.</param>
    /// <param name="grants">Grants to keep.</param>
    /// <param name="actor">Current user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static Task<string?> ReplaceForRole(IDataAccess db, int roleId, IReadOnlyList<FeatureGrantItem> grants, string actor, CancellationToken ct)
        => Replace(db, roleId, null, null, grants, actor, ct);

    /// <summary>Replaces Feature grants of a job title.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="jobTitleId">Job title identifier.</param>
    /// <param name="grants">Grants to keep.</param>
    /// <param name="actor">Current user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static Task<string?> ReplaceForJobTitle(IDataAccess db, int jobTitleId, IReadOnlyList<FeatureGrantItem> grants, string actor, CancellationToken ct)
        => Replace(db, null, jobTitleId, null, grants, actor, ct);

    /// <summary>Replaces Feature grants of a user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User identifier.</param>
    /// <param name="grants">Grants to keep.</param>
    /// <param name="actor">Current user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static Task<string?> ReplaceForUser(IDataAccess db, string userId, IReadOnlyList<FeatureGrantItem> grants, string actor, CancellationToken ct)
        => Replace(db, null, null, userId, grants, actor, ct);

    private static async Task<string?> Replace(
        IDataAccess db,
        int? roleId,
        int? jobTitleId,
        string? userId,
        IReadOnlyList<FeatureGrantItem> grants,
        string actor,
        CancellationToken ct)
    {
        var probe = new RolePermissionDto
        {
            IDRole = roleId,
            IDJobTitle = jobTitleId,
            IDUser = userId,
            IDFeature = grants.FirstOrDefault()?.IDFeature ?? 0
        };
        if (roleId is null && jobTitleId is null && string.IsNullOrWhiteSpace(userId))
        {
            return "Grant must have exactly one subject.";
        }

        if (roleId is int rid && !await Exists(db, "SELECT COUNT(1) FROM dbo.tbl_ID_Role WHERE Id = @Id AND IsDeleted = 0", new { Id = rid }, ct))
        {
            return "Role was not found.";
        }

        if (jobTitleId is int tid && !await Exists(db, "SELECT COUNT(1) FROM dbo.tbl_BRA_Branch WHERE Id = @Id AND IsDeleted = 0 AND Type = N'TitlePosition'", new { Id = tid }, ct))
        {
            return "Job title was not found.";
        }

        if (!string.IsNullOrWhiteSpace(userId) && !await Exists(db, "SELECT COUNT(1) FROM dbo.tbl_ID_User WHERE Id = @Id AND IsDeleted = 0", new { Id = userId }, ct))
        {
            return "User was not found.";
        }

        var items = grants
            .Where(g => g.IDFeature > 0)
            .GroupBy(g => g.IDFeature)
            .Select(g => g.Last())
            .ToArray();

        foreach (var grant in items)
        {
            probe.IDFeature = grant.IDFeature;
            probe.Visible = grant.Visible;
            probe.Scope = string.IsNullOrWhiteSpace(grant.Scope) ? null : grant.Scope.Trim();
            probe.DataBranches = NormalizeBranches(grant.DataBranches);
            var error = await ValidateGrant(db, probe, ct);
            if (error is not null) return error;
        }

        await using var tx = await db.BeginTransactionAsync(ct);
        var existing = await db.QueryAsync<int>(
            """
            SELECT Id FROM dbo.tbl_ID_RolePermission
            WHERE IsDeleted = 0
              AND ((@RoleId IS NOT NULL AND IDRole = @RoleId)
                OR (@JobTitleId IS NOT NULL AND IDJobTitle = @JobTitleId)
                OR (@UserId IS NOT NULL AND IDUser = @UserId))
            """,
            new { RoleId = roleId, JobTitleId = jobTitleId, UserId = userId },
            ct);
        if (existing.Count > 0)
        {
            await db.BulkDeleteAsync("dbo.tbl_ID_RolePermission", "Id", existing, cancellationToken: ct);
        }

        if (items.Length > 0)
        {
            var now = DateTime.UtcNow;
            var rows = items.Select(grant => new RolePermissionInsertRow
            {
                IDRole = roleId,
                IDJobTitle = jobTitleId,
                IDUser = userId,
                IDFeature = grant.IDFeature,
                Visible = grant.Visible,
                Scope = string.IsNullOrWhiteSpace(grant.Scope) ? null : grant.Scope.Trim(),
                DataBranches = NormalizeBranches(grant.DataBranches),
                CreatedBy = actor,
                CreatedDate = now,
                ModifiedBy = actor,
                ModifiedDate = now
            });
            await db.BulkInsertAsync("dbo.tbl_ID_RolePermission", rows, columns:
            [
                "IDRole", "IDJobTitle", "IDUser", "IDFeature", "Visible", "Scope", "DataBranches",
                "CreatedBy", "CreatedDate", "ModifiedBy", "ModifiedDate", "IsDeleted", "IsDisabled"
            ], cancellationToken: ct);
        }

        if (roleId is int eventRoleId)
        {
            await db.WriteOutboxEventAsync(
                RolePermissionChangedEvent.EventType,
                new RolePermissionChangedEvent(eventRoleId, items.Select(g => g.IDFeature).ToArray(), DateTime.UtcNow),
                ct);
        }

        await tx.CommitAsync(ct);
        db.InvalidatePermissionCache();
        return null;
    }

    private static async Task<IReadOnlyList<FeatureGrantDto>> ListGrants(IDataAccess db, string subjectFilter, object param, CancellationToken ct)
        => await db.QueryAsync<FeatureGrantDto>(
            $"""
            SELECT rp.Id, rp.IDFeature, f.Code, f.Name, rp.Visible, rp.Scope, rp.DataBranches
            FROM dbo.tbl_ID_RolePermission rp
            INNER JOIN dbo.tbl_ID_Feature f ON f.Id = rp.IDFeature AND f.IsDeleted = 0
            WHERE rp.IsDeleted = 0 AND {subjectFilter}
            ORDER BY f.Sort, f.Id
            """,
            param,
            cancellationToken: ct,
            role: DbRole.ReadOnly);

    private static async Task<bool> Exists(IDataAccess db, string sql, object param, CancellationToken ct)
        => await db.ExecuteScalarAsync<int>(sql, param, ct, role: DbRole.ReadOnly) > 0;

    private static string? NormalizeBranches(string? dataBranches)
    {
        var ids = ParseBranchIds(dataBranches);
        return ids.Count == 0 ? null : string.Join(",", ids);
    }

    private sealed class RolePermissionInsertRow
    {
        public int? IDRole { get; set; }
        public int? IDJobTitle { get; set; }
        public string? IDUser { get; set; }
        public int IDFeature { get; set; }
        public bool Visible { get; set; }
        public string? Scope { get; set; }
        public string? DataBranches { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedDate { get; set; }
        public string? ModifiedBy { get; set; }
        public DateTime ModifiedDate { get; set; }
        public bool IsDeleted { get; set; }
        public bool IsDisabled { get; set; }
    }
}

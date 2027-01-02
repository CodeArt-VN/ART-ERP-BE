using CA.DAL;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.Auth;

/// <summary>Loads the Feature rows the signed-in user may open.</summary>
public static partial class BS_Auth
{
    /// <summary>Returns Features visible to the signed-in user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">Signed-in user identifier.</param>
    /// <param name="hostUsers">Comma-separated HOST_Users names or emails.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The visible Features, or null when the user is missing.</returns>
    public static async Task<IReadOnlyList<MenuFormDto>?> Forms(IDataAccess db, string userId, string? hostUsers, CancellationToken ct)
    {
        var user = await db.QueryFirstOrDefaultAsync<FormUser>(
            """
            SELECT Id, UserName, Email
            FROM dbo.tbl_ID_User
            WHERE Id = @Id AND IsDeleted = 0 AND IsActive = 1
            """,
            new { Id = userId }, ct, role: DbRole.ReadOnly);
        if (user is null) return null;

        var catalog = await db.QueryAsync<MenuFormDto>(
            """
            SELECT Id, IDParent, Code, Name, Remark, Sort, Type, Icon, IsDisabled
            FROM dbo.tbl_ID_Feature
            WHERE IsDeleted = 0
            ORDER BY Sort, Id
            """,
            param: null,
            cancellationToken: ct,
            role: DbRole.ReadOnly);

        if (IsHostUser(user.UserName, user.Email, hostUsers))
        {
            foreach (var form in catalog)
            {
                form.Scope = "Branch";
                form.DataBranches = null;
            }

            return catalog;
        }

        var jobTitleId = await db.ExecuteScalarAsync<int?>(
            """
            SELECT TOP (1) s.IDJobTitle
            FROM dbo.tbl_CRM_Contact c
            INNER JOIN dbo.tbl_HRM_Staff s ON s.Id = c.RefId AND s.IsDeleted = 0
            WHERE c.IsDeleted = 0 AND c.IsDisabled = 0
              AND c.IDUser = @UserId
              AND c.IsStaff = 1
              AND c.RefId IS NOT NULL
              AND s.IDJobTitle IS NOT NULL
            """,
            new { UserId = userId }, ct, role: DbRole.ReadOnly);

        var grants = await db.QueryCachedAsync<FeatureGrantRow>(
            SqlHelpers.PermissionCachePrefix + userId,
            """
            SELECT rp.IDFeature, rp.Scope, rp.DataBranches
            FROM dbo.tbl_ID_RolePermission rp
            WHERE rp.IsDeleted = 0 AND rp.IsDisabled = 0 AND rp.Visible = 1
              AND (
                    rp.IDUser = @UserId
                 OR rp.IDRole IN (
                        SELECT ur.RoleId
                        FROM dbo.tbl_ID_UserRole ur
                        INNER JOIN dbo.tbl_ID_Role r ON r.Id = ur.RoleId AND r.IsDeleted = 0
                        WHERE ur.UserId = @UserId AND ur.IsDeleted = 0
                    )
                 OR (@JobTitleId IS NOT NULL AND rp.IDJobTitle = @JobTitleId)
              )
            """,
            new { UserId = userId, JobTitleId = jobTitleId },
            role: DbRole.ReadOnly,
            cancellationToken: ct);

        return FilterForms(catalog, grants);
    }

    private static bool IsHostUser(string? userName, string? email, string? hostUsers)
    {
        if (string.IsNullOrWhiteSpace(hostUsers)) return false;
        var hosts = hostUsers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(v => v.ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);
        if (hosts.Count == 0) return false;
        return MatchesHost(userName, hosts) || MatchesHost(email, hosts);
    }

    private static bool MatchesHost(string? value, HashSet<string> hosts)
        => !string.IsNullOrWhiteSpace(value) && hosts.Contains(value.Trim().ToLowerInvariant());

    private static IReadOnlyList<MenuFormDto> FilterForms(IReadOnlyList<MenuFormDto> catalog, IReadOnlyList<FeatureGrantRow> grants)
    {
        var merged = new Dictionary<int, FeatureGrantRow>();
        foreach (var grant in grants)
        {
            if (!merged.TryGetValue(grant.IDFeature, out var current))
            {
                merged[grant.IDFeature] = grant;
                continue;
            }

            current.Scope = WiderScope(current.Scope, grant.Scope);
            current.DataBranches = MergeBranches(current.DataBranches, grant.DataBranches);
        }

        var byId = catalog.ToDictionary(f => f.Id);
        var keep = new HashSet<int>();
        foreach (var featureId in merged.Keys)
        {
            if (!byId.TryGetValue(featureId, out var form)) continue;
            keep.Add(form.Id);
            var parentId = form.IDParent;
            while (parentId is int id && byId.TryGetValue(id, out var parent) && keep.Add(id))
            {
                parentId = parent.IDParent;
            }
        }

        return catalog.Where(form => keep.Contains(form.Id)).Select(form =>
        {
            if (merged.TryGetValue(form.Id, out var grant))
            {
                form.Scope = grant.Scope;
                form.DataBranches = grant.DataBranches;
            }

            return form;
        }).ToList();
    }

    private static string? WiderScope(string? left, string? right)
    {
        return Rank(left) >= Rank(right) ? left : right;

        static int Rank(string? scope) => scope switch
        {
            "Branch" => 3,
            "Team" => 2,
            "Own" => 1,
            _ => 0
        };
    }

    private static string? MergeBranches(string? left, string? right)
    {
        var ids = new List<int>();
        foreach (var value in new[] { left, right })
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (int.TryParse(part, out var id) && !ids.Contains(id)) ids.Add(id);
            }
        }

        return ids.Count == 0 ? null : string.Join(",", ids);
    }

    private sealed class FormUser
    {
        public string Id { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string? Email { get; set; }
    }

    private sealed class FeatureGrantRow
    {
        public int IDFeature { get; set; }
        public string? Scope { get; set; }
        public string? DataBranches { get; set; }
    }
}

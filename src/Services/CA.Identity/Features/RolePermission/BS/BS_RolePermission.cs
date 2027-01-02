using CA.DAL;
using CA.Identity.Infrastructure;
using AsyncTask = System.Threading.Tasks.Task;

namespace CA.Identity.Features.RolePermission;

/// <summary>Business rules for Feature grants.</summary>
public static partial class BS_RolePermission
{
    private static readonly HashSet<string> DataBranchTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Company", "Branch", "OfficeCenter", "Department"
    };

    private static readonly HashSet<string> Scopes = new(StringComparer.Ordinal)
    {
        "Own", "Team", "Branch"
    };

    /// <summary>CRUD hooks for Feature grants.</summary>
    public static readonly CrudHooks<RolePermissionDto> Hooks = new()
    {
        Validate = Validate,
        AfterSave = AfterSave,
        AfterDelete = AfterDelete
    };

    /// <summary>Validates one Feature grant before saving.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>Error message or null when valid.</returns>
    public static string? Validate(CrudSaveContext<RolePermissionDto> save)
        => ValidateGrant(save.Context.Db, save.Item, save.Context.CancellationToken).GetAwaiter().GetResult();

    /// <summary>Invalidates permission cache after a grant save.</summary>
    /// <param name="save">Save context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask AfterSave(CrudSaveContext<RolePermissionDto> save)
    {
        save.Context.Db.InvalidatePermissionCache();
        return AsyncTask.CompletedTask;
    }

    /// <summary>Invalidates permission cache after a grant delete.</summary>
    /// <param name="delete">Delete context.</param>
    /// <returns>A completed task.</returns>
    public static AsyncTask AfterDelete(CrudDeleteContext delete)
    {
        delete.Context.Db.InvalidatePermissionCache();
        return AsyncTask.CompletedTask;
    }

    /// <summary>Validates subject, Feature, Scope, and DataBranches.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="item">Grant row.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static async Task<string?> ValidateGrant(IDataAccess db, RolePermissionDto item, CancellationToken ct)
    {
        var subjects = (item.IDRole.HasValue ? 1 : 0)
            + (item.IDJobTitle.HasValue ? 1 : 0)
            + (!string.IsNullOrWhiteSpace(item.IDUser) ? 1 : 0);
        if (subjects != 1) return "Grant must have exactly one subject.";

        if (item.IDFeature <= 0) return "Feature is required.";
        var feature = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.tbl_ID_Feature WHERE Id = @Id AND IsDeleted = 0",
            new { Id = item.IDFeature }, ct, role: DbRole.ReadOnly);
        if (feature == 0) return "Feature was not found.";

        if (item.IDRole is int roleId)
        {
            var role = await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.tbl_ID_Role WHERE Id = @Id AND IsDeleted = 0",
                new { Id = roleId }, ct, role: DbRole.ReadOnly);
            if (role == 0) return "Role was not found.";
        }

        if (item.IDJobTitle is int jobTitleId)
        {
            var title = await db.ExecuteScalarAsync<int>(
                """
                SELECT COUNT(1) FROM dbo.tbl_BRA_Branch
                WHERE Id = @Id AND IsDeleted = 0 AND Type = N'TitlePosition'
                """,
                new { Id = jobTitleId }, ct, role: DbRole.ReadOnly);
            if (title == 0) return "Job title was not found.";
        }

        if (!string.IsNullOrWhiteSpace(item.IDUser))
        {
            var user = await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.tbl_ID_User WHERE Id = @Id AND IsDeleted = 0",
                new { Id = item.IDUser }, ct, role: DbRole.ReadOnly);
            if (user == 0) return "User was not found.";
        }

        if (!string.IsNullOrWhiteSpace(item.Scope) && !Scopes.Contains(item.Scope.Trim()))
        {
            return "Scope must be Own, Team, or Branch.";
        }

        if (!TryParseBranchIds(item.DataBranches, out _))
        {
            return "DataBranches must be comma-separated branch identifiers.";
        }

        return await ValidateDataBranches(db, item.DataBranches, ct);
    }

    /// <summary>Validates DataBranches identifiers and node types.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="dataBranches">Comma-separated branch identifiers.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static async Task<string?> ValidateDataBranches(IDataAccess db, string? dataBranches, CancellationToken ct)
    {
        var ids = ParseBranchIds(dataBranches);
        if (ids.Count == 0) return null;

        var rows = await db.QueryAsync<BranchTypeRow>(
            """
            SELECT Id, Type
            FROM dbo.tbl_BRA_Branch
            WHERE IsDeleted = 0 AND Id IN @Ids
            """,
            new { Ids = ids.ToArray() },
            cancellationToken: ct,
            role: DbRole.ReadOnly);
        if (rows.Count != ids.Count) return "One or more data branches were not found.";
        if (rows.Any(r => string.IsNullOrWhiteSpace(r.Type) || !DataBranchTypes.Contains(r.Type)))
        {
            return "Data branches must be Company, Branch, OfficeCenter, or Department.";
        }

        return null;
    }

    /// <summary>Parses comma-separated branch identifiers.</summary>
    /// <param name="dataBranches">Stored DataBranches value.</param>
    /// <returns>Distinct branch identifiers.</returns>
    public static IReadOnlyList<int> ParseBranchIds(string? dataBranches)
        => TryParseBranchIds(dataBranches, out var ids) ? ids : [];

    /// <summary>Tries to parse comma-separated branch identifiers.</summary>
    /// <param name="dataBranches">Stored DataBranches value.</param>
    /// <param name="ids">Parsed identifiers.</param>
    /// <returns>True when every token is an integer.</returns>
    public static bool TryParseBranchIds(string? dataBranches, out List<int> ids)
    {
        ids = [];
        if (string.IsNullOrWhiteSpace(dataBranches)) return true;
        foreach (var part in dataBranches.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, out var id)) return false;
            if (!ids.Contains(id)) ids.Add(id);
        }

        return true;
    }

    private sealed class BranchTypeRow
    {
        public int Id { get; set; }
        public string? Type { get; set; }
    }
}

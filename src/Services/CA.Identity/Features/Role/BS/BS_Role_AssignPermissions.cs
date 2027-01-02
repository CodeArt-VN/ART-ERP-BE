using CA.DAL;
using CA.Identity.Features.RolePermission;

namespace CA.Identity.Features.Role;

public static partial class BS_Role
{
    /// <summary>Replaces the Feature grants of a role.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="roleId">Role identifier.</param>
    /// <param name="grants">Feature grants to assign.</param>
    /// <param name="actor">Current user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static Task<string?> AssignPermissions(IDataAccess db, int roleId, IReadOnlyList<FeatureGrantItem> grants, string actor, CancellationToken ct)
        => BS_RolePermission.ReplaceForRole(db, roleId, grants, actor, ct);
}

using CA.DAL;
using CA.Identity.Features.RolePermission;

namespace CA.Identity.Features.User;

public static partial class BS_User
{
    /// <summary>Replaces the Feature grants of a user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userId">User identifier.</param>
    /// <param name="grants">Feature grants to assign.</param>
    /// <param name="actor">Current user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static Task<string?> AssignPermissions(IDataAccess db, string userId, IReadOnlyList<FeatureGrantItem> grants, string actor, CancellationToken ct)
        => BS_RolePermission.ReplaceForUser(db, userId, grants, actor, ct);
}

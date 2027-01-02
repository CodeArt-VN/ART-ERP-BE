using CA.DAL;
using CA.Identity.Features.RolePermission;

namespace CA.Identity.Features.JobTitle;

/// <summary>Job-title Feature grant actions.</summary>
public static class BS_JobTitle
{
    /// <summary>Replaces the Feature grants of a job title.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="jobTitleId">Job title identifier.</param>
    /// <param name="grants">Feature grants to assign.</param>
    /// <param name="actor">Current user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Error message or null.</returns>
    public static Task<string?> AssignPermissions(IDataAccess db, int jobTitleId, IReadOnlyList<FeatureGrantItem> grants, string actor, CancellationToken ct)
        => BS_RolePermission.ReplaceForJobTitle(db, jobTitleId, grants, actor, ct);
}

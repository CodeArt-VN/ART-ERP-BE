namespace CA.Identity.Features.RolePermission;

/// <summary>Extra grant fields that are not table columns.</summary>
public partial class RolePermissionDto
{
}

/// <summary>One Feature grant for a role, job title, or user.</summary>
/// <param name="IDFeature">Feature identifier.</param>
/// <param name="Visible">Whether the subject may open the Feature.</param>
/// <param name="Scope">Data scope: Own, Team, or Branch.</param>
/// <param name="DataBranches">Comma-separated highest branch identifiers.</param>
public sealed record FeatureGrantItem(int IDFeature, bool Visible = true, string? Scope = null, string? DataBranches = null);

/// <summary>Replace payload for Feature grants of one subject.</summary>
/// <param name="Grants">Feature grants to keep.</param>
public sealed record AssignFeatureGrantsRequest(IReadOnlyList<FeatureGrantItem>? Grants);

/// <summary>Feature grant row returned to the admin UI.</summary>
public sealed class FeatureGrantDto
{
    /// <summary>Grant identifier.</summary>
    public int Id { get; set; }

    /// <summary>Feature identifier.</summary>
    public int IDFeature { get; set; }

    /// <summary>Feature code.</summary>
    public string? Code { get; set; }

    /// <summary>Feature name.</summary>
    public string? Name { get; set; }

    /// <summary>Whether the subject may open the Feature.</summary>
    public bool Visible { get; set; }

    /// <summary>Data scope.</summary>
    public string? Scope { get; set; }

    /// <summary>Comma-separated highest branch identifiers.</summary>
    public string? DataBranches { get; set; }
}

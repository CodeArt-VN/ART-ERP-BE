using System.Text.RegularExpressions;

namespace CA.Identity.Features.Permission;

/// <summary>Extra permission fields that are not table columns.</summary>
public partial class PermissionDto
{
    /// <summary>Permission code pattern <c>module.resource.action</c>.</summary>
    public static readonly Regex CodePattern = new("^[a-z][a-z0-9]*(\\.[a-z][a-z0-9]*){2}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
}

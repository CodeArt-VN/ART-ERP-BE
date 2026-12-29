namespace CA.Identity.Features.Auth;

/// <summary>Signed-in user profile with roles and permission codes.</summary>
/// <param name="Id">User identifier.</param>
/// <param name="UserName">Login name.</param>
/// <param name="Email">Email address.</param>
/// <param name="FullName">Display name.</param>
/// <param name="Roles">Assigned role codes.</param>
/// <param name="Permissions">Assigned permission codes.</param>
public sealed record MeResponse(
    string Id,
    string UserName,
    string? Email,
    string? FullName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

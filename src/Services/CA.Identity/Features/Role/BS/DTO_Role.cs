namespace CA.Identity.Features.Role;

/// <summary>Extra role fields that are not table columns.</summary>
public partial class RoleDto
{
}

/// <summary>Role identifiers assigned to a user, or permission identifiers assigned to a role.</summary>
/// <param name="Ids">Identifiers to assign.</param>
public sealed record AssignIdsRequest(IReadOnlyList<int> Ids);

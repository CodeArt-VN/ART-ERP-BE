namespace CA.Identity.Contracts;

/// <summary>Raised when the permissions of a role change.</summary>
/// <param name="TenantId">Tenant of the role.</param>
/// <param name="RoleId">Role identifier.</param>
/// <param name="PermissionIds">Permission identifiers now assigned to the role.</param>
/// <param name="OccurredAt">Time of the event.</param>
public sealed record RolePermissionChangedEvent(string TenantId, int RoleId, IReadOnlyList<int> PermissionIds, DateTime OccurredAt)
{
    /// <summary>Outbox message type.</summary>
    public const string EventType = "Identity.RolePermissionChanged.v1";
}

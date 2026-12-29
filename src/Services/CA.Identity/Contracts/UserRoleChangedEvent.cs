namespace CA.Identity.Contracts;

/// <summary>Raised when the roles of a user change.</summary>
/// <param name="TenantId">Tenant of the user.</param>
/// <param name="UserId">User identifier.</param>
/// <param name="RoleIds">Role identifiers now assigned to the user.</param>
/// <param name="OccurredAt">Time of the event.</param>
public sealed record UserRoleChangedEvent(string TenantId, string UserId, IReadOnlyList<int> RoleIds, DateTime OccurredAt)
{
    /// <summary>Outbox message type.</summary>
    public const string EventType = "Identity.UserRoleChanged.v1";
}

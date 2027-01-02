namespace CA.Identity.Contracts;

/// <summary>Raised when the Feature grants of a role change.</summary>
/// <param name="RoleId">Role identifier.</param>
/// <param name="FeatureIds">Feature identifiers now assigned to the role.</param>
/// <param name="OccurredAt">Time of the event.</param>
public sealed record RolePermissionChangedEvent(int RoleId, IReadOnlyList<int> FeatureIds, DateTime OccurredAt)
{
    /// <summary>Outbox message type.</summary>
    public const string EventType = "Identity.RolePermissionChanged.v1";
}

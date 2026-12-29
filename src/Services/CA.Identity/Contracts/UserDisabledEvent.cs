namespace CA.Identity.Contracts;

/// <summary>Raised when a user account is disabled or deleted.</summary>
/// <param name="TenantId">Tenant of the user.</param>
/// <param name="UserId">User identifier.</param>
/// <param name="OccurredAt">Time of the event.</param>
public sealed record UserDisabledEvent(string TenantId, string UserId, DateTime OccurredAt)
{
    /// <summary>Outbox message type.</summary>
    public const string EventType = "Identity.UserDisabled.v1";
}

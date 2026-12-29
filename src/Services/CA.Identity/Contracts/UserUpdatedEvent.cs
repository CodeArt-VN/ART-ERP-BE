namespace CA.Identity.Contracts;

/// <summary>Raised when a user account is updated.</summary>
/// <param name="TenantId">Tenant of the user.</param>
/// <param name="UserId">User identifier.</param>
/// <param name="UserName">Login name.</param>
/// <param name="Email">Email address, if any.</param>
/// <param name="OccurredAt">Time of the event.</param>
public sealed record UserUpdatedEvent(string TenantId, string UserId, string UserName, string? Email, DateTime OccurredAt)
{
    /// <summary>Outbox message type.</summary>
    public const string EventType = "Identity.UserUpdated.v1";
}

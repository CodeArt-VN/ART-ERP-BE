namespace CA.Identity.Contracts;

/// <summary>Raised when a user account is created.</summary>
/// <param name="UserId">User identifier.</param>
/// <param name="UserName">Login name.</param>
/// <param name="Email">Email address, if any.</param>
/// <param name="OccurredAt">Time of the event.</param>
public sealed record UserCreatedEvent(string UserId, string UserName, string? Email, DateTime OccurredAt)
{
    /// <summary>Outbox message type.</summary>
    public const string EventType = "Identity.UserCreated.v1";
}

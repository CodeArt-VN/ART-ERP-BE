namespace CA.Identity.Contracts;

/// <summary>Raised when a user's security stamp changes and earlier sessions become invalid.</summary>
/// <param name="UserId">User identifier.</param>
/// <param name="SecurityStamp">New security stamp.</param>
/// <param name="Reason">Reason for the change.</param>
/// <param name="OccurredAtUtc">Time of the change.</param>
public sealed record SecurityStampChanged(string UserId, string SecurityStamp, string Reason, DateTime OccurredAtUtc)
{
    /// <summary>Outbox message type.</summary>
    public const string EventType = "Identity.SecurityStampChanged.v1";
}

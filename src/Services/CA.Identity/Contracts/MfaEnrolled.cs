namespace CA.Identity.Contracts;

/// <summary>Raised when a user activates an MFA factor.</summary>
/// <param name="TenantId">Tenant of the user.</param>
/// <param name="UserId">User identifier.</param>
/// <param name="FactorId">Activated factor.</param>
/// <param name="FactorType">Type of the activated factor.</param>
/// <param name="OccurredAtUtc">Time of the enrollment.</param>
public sealed record MfaEnrolled(string TenantId, string UserId, Guid FactorId, string FactorType, DateTime OccurredAtUtc)
{
    /// <summary>Outbox message type.</summary>
    public const string EventType = "Identity.MfaEnrolled.v1";
}

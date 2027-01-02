using CA.Identity.Features.MfaEnrollment;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.MfaChallenge;

/// <summary>WebAuthn request options for a passkey assertion.</summary>
/// <param name="Challenge">Base64Url challenge.</param>
/// <param name="RpId">Relying party id.</param>
/// <param name="Timeout">Ceremony timeout in milliseconds.</param>
/// <param name="UserVerification">User verification requirement.</param>
/// <param name="AllowCredentials">Credentials that may answer the challenge.</param>
public sealed record WebAuthnRequestOptions(
    string Challenge,
    string RpId,
    int Timeout,
    string UserVerification,
    IReadOnlyList<WebAuthnCredentialDescriptor> AllowCredentials);

/// <summary>MFA challenge created for login or step-up.</summary>
/// <param name="ChallengeId">Challenge identifier.</param>
/// <param name="FactorType">Selected factor type.</param>
/// <param name="ExpiresAt">Challenge expiry.</param>
/// <param name="Hint">Masked email destination when the factor is EmailOtp.</param>
/// <param name="MatchingNumber">Number-matching value for push.</param>
/// <param name="WebAuthn">Passkey request options when the factor is WebAuthn.</param>
public sealed record ChallengeCreateResponse(
    string ChallengeId,
    string FactorType,
    DateTimeOffset ExpiresAt,
    string? Hint,
    string? MatchingNumber,
    WebAuthnRequestOptions? WebAuthn);

/// <summary>Available MFA factors for the current session.</summary>
/// <param name="Factors">Factors the user may choose.</param>
public sealed record StepUpFactorsResponse(IReadOnlyList<FactorOption> Factors);

/// <summary>Step-up result: either the factor list or a created challenge. Unused fields are omitted.</summary>
/// <param name="Factors">Factors when no type was selected.</param>
/// <param name="ChallengeId">Challenge identifier when a factor was selected.</param>
/// <param name="FactorType">Selected factor type.</param>
/// <param name="ExpiresAt">Challenge expiry.</param>
/// <param name="Hint">Masked email destination.</param>
/// <param name="MatchingNumber">Push matching number.</param>
/// <param name="WebAuthn">Passkey request options.</param>
public sealed record StepUpResponse(
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FactorOption>? Factors = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? ChallengeId = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? FactorType = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ExpiresAt = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Hint = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? MatchingNumber = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] WebAuthnRequestOptions? WebAuthn = null);

/// <summary>Push challenge is still waiting for the device.</summary>
/// <param name="Status">Always <c>pending</c>.</param>
/// <param name="ExpiresAt">Challenge expiry.</param>
public sealed record ChallengePendingResponse(string Status, DateTimeOffset ExpiresAt);

/// <summary>Push device decision recorded by the server.</summary>
/// <param name="Status"><c>approved</c> or <c>denied</c>.</param>
public sealed record PushRespondResponse(string Status);

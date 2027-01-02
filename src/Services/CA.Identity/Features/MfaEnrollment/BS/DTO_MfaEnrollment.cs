using CA.Identity.Infrastructure;

namespace CA.Identity.Features.MfaEnrollment;

/// <summary>TOTP enrollment start payload.</summary>
/// <param name="ChallengeId">Enrollment challenge identifier.</param>
/// <param name="FactorId">Pending TOTP factor identifier.</param>
/// <param name="Secret">Base32 TOTP secret.</param>
/// <param name="OtpAuthUri">otpauth URI for authenticator apps.</param>
/// <param name="ExpiresAt">Challenge expiry.</param>
public sealed record EnrollTotpResponse(
    string ChallengeId,
    Guid FactorId,
    string Secret,
    string OtpAuthUri,
    DateTimeOffset ExpiresAt);

/// <summary>Email OTP enrollment start payload.</summary>
/// <param name="ChallengeId">Enrollment challenge identifier.</param>
/// <param name="FactorId">Pending email factor identifier.</param>
/// <param name="Hint">Masked destination email.</param>
/// <param name="ExpiresAt">Challenge expiry.</param>
public sealed record EnrollEmailOtpResponse(
    string ChallengeId,
    Guid FactorId,
    string? Hint,
    DateTimeOffset ExpiresAt);

/// <summary>Public-key credential descriptor used by WebAuthn ceremonies.</summary>
/// <param name="Type">Credential type; always <c>public-key</c>.</param>
/// <param name="Id">Base64Url credential identifier.</param>
/// <param name="Transports">Authenticator transports.</param>
public sealed record WebAuthnCredentialDescriptor(
    string Type,
    string Id,
    IReadOnlyList<string> Transports);

/// <summary>Relying party identifier and display name.</summary>
/// <param name="Id">RP id.</param>
/// <param name="Name">RP display name.</param>
public sealed record WebAuthnRpEntity(string Id, string Name);

/// <summary>WebAuthn user entity sent to the authenticator.</summary>
/// <param name="Id">Base64Url user handle.</param>
/// <param name="Name">User name.</param>
/// <param name="DisplayName">Display name.</param>
public sealed record WebAuthnUserEntity(string Id, string Name, string DisplayName);

/// <summary>Accepted public-key algorithm.</summary>
/// <param name="Type">Credential type; always <c>public-key</c>.</param>
/// <param name="Alg">COSE algorithm identifier.</param>
public sealed record WebAuthnPubKeyCredParam(string Type, int Alg);

/// <summary>Authenticator selection criteria for passkey registration.</summary>
/// <param name="ResidentKey">Resident key requirement.</param>
/// <param name="UserVerification">User verification requirement.</param>
public sealed record WebAuthnAuthenticatorSelection(string ResidentKey, string UserVerification);

/// <summary>WebAuthn creation options returned when passkey registration starts.</summary>
/// <param name="Challenge">Base64Url challenge.</param>
/// <param name="Rp">Relying party.</param>
/// <param name="User">User entity.</param>
/// <param name="PubKeyCredParams">Accepted algorithms.</param>
/// <param name="Timeout">Ceremony timeout in milliseconds.</param>
/// <param name="Attestation">Attestation conveyance.</param>
/// <param name="AuthenticatorSelection">Authenticator selection.</param>
/// <param name="ExcludeCredentials">Credentials that must not be registered again.</param>
public sealed record WebAuthnCreationOptions(
    string Challenge,
    WebAuthnRpEntity Rp,
    WebAuthnUserEntity User,
    IReadOnlyList<WebAuthnPubKeyCredParam> PubKeyCredParams,
    int Timeout,
    string Attestation,
    WebAuthnAuthenticatorSelection AuthenticatorSelection,
    IReadOnlyList<WebAuthnCredentialDescriptor> ExcludeCredentials);

/// <summary>Passkey registration start payload.</summary>
/// <param name="ChallengeId">Enrollment challenge identifier.</param>
/// <param name="ExpiresAt">Challenge expiry.</param>
/// <param name="PublicKey">WebAuthn creation options.</param>
public sealed record BeginWebAuthnResponse(
    string ChallengeId,
    DateTimeOffset ExpiresAt,
    WebAuthnCreationOptions PublicKey);

/// <summary>Push device bound during enrollment. <c>DeviceSecret</c> is returned once.</summary>
/// <param name="Id">Factor identifier.</param>
/// <param name="Type">Factor type; always <c>Push</c>.</param>
/// <param name="DisplayName">Device display name.</param>
/// <param name="Provider">APNs or FCM.</param>
/// <param name="DeviceId">Stable device identifier.</param>
/// <param name="DeviceSecret">Secret the device uses to answer challenges.</param>
public sealed record PushEnrolledFactor(
    Guid Id,
    string Type,
    string? DisplayName,
    string Provider,
    string DeviceId,
    string DeviceSecret);

/// <summary>Enrollment completion with a named factor and replacement tokens.</summary>
/// <param name="Factor">Activated factor.</param>
/// <param name="Tokens">Replacement session tokens.</param>
public sealed record EnrollmentCompleteResponse(FactorOption Factor, TokenResponse Tokens);

/// <summary>Push enrollment completion. Factor includes the one-time device secret.</summary>
/// <param name="Factor">Bound push device.</param>
/// <param name="Tokens">Replacement session tokens.</param>
public sealed record PushEnrollmentCompleteResponse(PushEnrolledFactor Factor, TokenResponse Tokens);

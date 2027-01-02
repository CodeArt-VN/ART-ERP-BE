using System.Security.Cryptography;
using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace CA.Identity.Features.MfaEnrollment;

/// <summary>Request to finish passkey registration. Binary fields are Base64Url.</summary>
/// <param name="ChallengeId">Challenge returned by BeginWebAuthn.</param>
/// <param name="ClientDataJson">Client data JSON.</param>
/// <param name="AttestationObject">Attestation object.</param>
/// <param name="DisplayName">Optional name of the passkey.</param>
/// <param name="Transports">Optional transports reported by the authenticator.</param>
/// <param name="EnrollmentToken">Pre-auth token when login requires enrollment.</param>
public sealed record FinishWebAuthnRequest(
    string ChallengeId,
    string ClientDataJson,
    string AttestationObject,
    string? DisplayName = null,
    string[]? Transports = null,
    string? EnrollmentToken = null)
{
    /// <summary>Describes the request without revealing the token.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => nameof(FinishWebAuthnRequest);
}

/// <summary>Finishes passkey registration.</summary>
public static class FinishWebAuthn
{
    private static readonly HashSet<string> KnownTransports = ["usb", "nfc", "ble", "internal", "hybrid", "smart-card"];

    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(FinishWebAuthnRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ChallengeId) || request.ChallengeId.Length > 128) return "ChallengeId is invalid.";
        if (string.IsNullOrEmpty(request.ClientDataJson) || request.ClientDataJson.Length > 32_768) return "ClientDataJson is invalid.";
        if (string.IsNullOrEmpty(request.AttestationObject) || request.AttestationObject.Length > 32_768) return "AttestationObject is invalid.";
        if (request.DisplayName is { Length: > 128 }) return "DisplayName max length is 128.";
        if (request.Transports is { Length: > 8 }) return "Transports is invalid.";
        if (request.EnrollmentToken is { Length: > 128 }) return "EnrollmentToken is invalid.";
        return null;
    }

    /// <summary>Registers the finish passkey registration endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Mfa/Enrollment/WebAuthn/Finish", Handle)
            .AllowAnonymous()
            .WithTags("MfaEnrollment")
            .WithSummary("Finish passkey registration")
            .Produces<EnrollmentCompleteResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
            .Produces<ProblemDetails>(StatusCodes.Status409Conflict);

    /// <summary>Verifies the attestation and stores the passkey.</summary>
    /// <param name="request">Registration response.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="webAuthn">WebAuthn helper.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The registered passkey and replacement tokens.</returns>
    /// <response code="200">Passkey registered.</response>
    /// <response code="400">Invalid input or attestation.</response>
    /// <response code="401">Invalid challenge.</response>
    /// <response code="403">Step-up or re-authentication required.</response>
    /// <response code="409">Passkey already registered.</response>
    private static async Task<IResult> Handle(FinishWebAuthnRequest request, AuthService auth, WebAuthnHelper webAuthn, CancellationToken ct)
    {
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);

        var (caller, denied) = await auth.ResolveEnrollmentCallerAsync(request.EnrollmentToken, ct);
        if (caller is null) return denied!;

        var challenge = await EnrollmentChallenge.LoadAsync(auth, caller, request.ChallengeId, MfaFactorType.WebAuthn, ct);
        if (challenge?.WebAuthn is not { } ceremony
            || await auth.Challenges.TryConsumeAsync(auth.TenantId, challenge.Id, ct) is null)
        {
            return AuthResults.InvalidChallenge();
        }

        var user = caller.User;
        WebAuthnCredential credential;
        try
        {
            credential = webAuthn.FinishRegistration(auth.TenantId, ceremony, request.ClientDataJson, request.AttestationObject);
        }
        catch (WebAuthnException ex)
        {
            await auth.AuditAsync(user.Id, "MfaEnrolled", "Failure", ct, ex.Message, MfaFactorType.WebAuthn, challengeRef: challenge.Ref);
            return AuthResults.Error(StatusCodes.Status400BadRequest, "invalid_attestation", "The passkey registration could not be verified.");
        }

        var factorId = Guid.NewGuid();
        var displayName = request.DisplayName?.Trim();
        var transports = string.Join(',', (request.Transports ?? []).Where(KnownTransports.Contains).Distinct());
        try
        {
            await using var tx = await auth.Db.BeginTransactionAsync(ct);
            if (!await auth.LockUserAsync(user, ct)) return AuthResults.Conflict("The account changed. Sign in again.");
            await auth.Db.ExecuteAsync(
                """
                INSERT INTO dbo.tbl_ID_MfaFactor
                    (Id, UserId, FactorType, Status, DisplayName, CredentialId, CredentialIdHash, PublicKey, CoseAlgorithm,
                     SignCount, RpId, UserHandle, AaGuid, Transports, IsBackupEligible, IsBackedUp, ConfirmedAtUtc)
                VALUES
                    (@Id, @UserId, 'WebAuthn', 'Active', @DisplayName, @CredentialId, @CredentialIdHash, @PublicKey, @Algorithm,
                     @SignCount, @RpId, @UserHandle, @AaGuid, @Transports, @IsBackupEligible, @IsBackedUp, SYSUTCDATETIME())
                """,
                new
                {
                    Id = factorId,
                    UserId = user.Id,
                    DisplayName = displayName,
                    credential.CredentialId,
                    CredentialIdHash = SHA256.HashData(credential.CredentialId),
                    credential.PublicKey,
                    credential.Algorithm,
                    credential.SignCount,
                    ceremony.RpId,
                    ceremony.UserHandle,
                    credential.AaGuid,
                    Transports = transports.Length == 0 ? null : transports,
                    credential.IsBackupEligible,
                    credential.IsBackedUp
                }, ct);
            await auth.RecordEnrollmentAsync(user, factorId, MfaFactorType.WebAuthn, ct);
            await tx.CommitAsync(ct);
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return AuthResults.Conflict("This passkey is already registered.");
        }

        return await auth.CompleteEnrollmentAsync(caller, MfaFactorType.WebAuthn,
            new FactorOption(factorId, nameof(MfaFactorType.WebAuthn), displayName, null), ct);
    }
}

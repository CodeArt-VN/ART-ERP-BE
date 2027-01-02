using System.Security.Cryptography;
using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.MfaChallenge;

/// <summary>Answer to an MFA challenge.</summary>
/// <param name="ChallengeId">Challenge identifier.</param>
/// <param name="Code">TOTP, email, or recovery code.</param>
/// <param name="WebAuthn">Passkey assertion.</param>
/// <param name="RememberDevice">Whether to trust this device after login.</param>
/// <param name="DeviceName">Name of the trusted device.</param>
public sealed record VerifyChallengeRequest(
    string ChallengeId,
    string? Code = null,
    WebAuthnAssertion? WebAuthn = null,
    bool RememberDevice = false,
    string? DeviceName = null)
{
    /// <summary>Describes the request without revealing secrets.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => nameof(VerifyChallengeRequest);
}

/// <summary>Decision sent by a bound push device.</summary>
/// <param name="PushReference">Reference received in the push notification.</param>
/// <param name="DeviceSecret">Secret issued when the device was bound.</param>
/// <param name="Selection">Number selected on the device.</param>
/// <param name="Deny">Whether the user denied the request.</param>
public sealed record PushResponseRequest(string PushReference, string DeviceSecret, string? Selection = null, bool Deny = false)
{
    /// <summary>Describes the request without revealing secrets.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => nameof(PushResponseRequest);
}

/// <summary>Verifies an MFA challenge and mints tokens.</summary>
public static class VerifyChallenge
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(VerifyChallengeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ChallengeId) || request.ChallengeId.Length > 128) return "ChallengeId is invalid.";
        if (request.Code is { Length: > 32 }) return "Code is invalid.";
        if (request.DeviceName is { Length: > 128 }) return "DeviceName max length is 128.";
        return null;
    }

    /// <summary>Validates a push decision. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? ValidatePush(PushResponseRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.PushReference) || request.PushReference.Length > 128) return "PushReference is invalid.";
        if (string.IsNullOrWhiteSpace(request.DeviceSecret) || request.DeviceSecret.Length > 128) return "DeviceSecret is invalid.";
        if (!request.Deny && (request.Selection is not { Length: 2 or 3 } || !request.Selection.All(char.IsAsciiDigit)))
            return "Selection must be the 2- or 3-digit matching number.";
        return null;
    }

    /// <summary>Registers the verify and push response endpoints.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/Identity/Mfa/Challenge/Verify", Handle)
            .AllowAnonymous()
            .WithTags("MfaChallenge")
            .WithSummary("Verify an MFA challenge")
            .Produces<TokenResponse>()
            .Produces<ChallengePendingResponse>(StatusCodes.Status202Accepted)
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden);
        app.MapPost("/api/v1/Identity/Mfa/Challenge/Push/Respond", HandlePush)
            .AllowAnonymous()
            .WithTags("MfaChallenge")
            .WithSummary("Answer a push challenge from a bound device")
            .Produces<PushRespondResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status409Conflict);
    }

    /// <summary>Verifies the answer and issues tokens for the login or step-up session.</summary>
    /// <param name="request">Challenge answer.</param>
    /// <param name="mfa">MFA challenge service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Issued tokens, or a pending status for push.</returns>
    /// <response code="200">Verified and tokens issued.</response>
    /// <response code="202">Waiting for push approval.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Invalid challenge or answer.</response>
    /// <response code="403">Push request denied.</response>
    private static async Task<IResult> Handle(VerifyChallengeRequest request, MfaChallengeService mfa, CancellationToken ct)
    {
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);
        if (await mfa.LoadAsync(request.ChallengeId, ct) is not { } loaded) return AuthResults.InvalidChallenge();

        return await mfa.VerifyAsync(loaded.Challenge, loaded.User, request.Code?.Trim(), request.WebAuthn, request.RememberDevice, request.DeviceName, ct);
    }

    /// <summary>Records the number-matching decision of a bound push device.</summary>
    /// <param name="request">Device decision.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The recorded decision.</returns>
    /// <response code="200">Decision recorded.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Invalid challenge or device.</response>
    /// <response code="409">Already answered.</response>
    private static async Task<IResult> HandlePush(PushResponseRequest request, AuthService auth, CancellationToken ct)
    {
        if (ValidatePush(request) is { } error) return AuthResults.BadRequest(error);

        var challenge = await auth.Challenges.FindByPushReferenceAsync(auth.TenantId, request.PushReference, ct);
        if (challenge is not { Push: { } push, FactorId: { } factorId }) return AuthResults.InvalidChallenge();

        var user = await auth.LoadChallengeUserAsync(challenge, ct);
        var factor = user is null ? null : await auth.GetFactorAsync(user.Id, factorId, "Active", ct);
        if (user is null || factor?.PushDeviceSecretHash is null
            || !CryptographicOperations.FixedTimeEquals(factor.PushDeviceSecretHash, AuthService.HashToken(request.DeviceSecret)))
        {
            return AuthResults.InvalidChallenge();
        }

        if (push.Status != PushChallengeStatus.Pending) return AuthResults.Conflict("This request was already answered.");

        var approved = !request.Deny && push.Matches(challenge.Ref, request.Selection);
        var status = approved ? PushChallengeStatus.Approved : PushChallengeStatus.Denied;
        if (await auth.Challenges.TryUpdateAsync(challenge with { Push = push with { Status = status } }, ct) is null)
        {
            return AuthResults.Conflict("This request was already answered.");
        }

        if (!approved && !request.Deny)
        {
            await auth.RecordFailureAsync(user, ct);
        }

        await auth.AuditAsync(user.Id, "PushResponded", approved ? "Success" : "Failure", ct,
            approved ? null : request.Deny ? "Denied" : "NumberMismatch", MfaFactorType.Push, factorId, challenge.Ref);
        return AuthResults.Ok(auth.Http, new PushRespondResponse(status.ToString().ToLowerInvariant()));
    }
}

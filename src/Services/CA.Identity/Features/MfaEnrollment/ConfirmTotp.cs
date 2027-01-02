using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.MfaEnrollment;

/// <summary>Request to confirm TOTP enrollment.</summary>
/// <param name="ChallengeId">Challenge returned when enrollment started.</param>
/// <param name="Code">Current code from the authenticator app.</param>
/// <param name="EnrollmentToken">Pre-auth token when login requires enrollment.</param>
public sealed record ConfirmTotpRequest(string ChallengeId, string Code, string? EnrollmentToken = null)
{
    /// <summary>Describes the request without revealing secrets.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => nameof(ConfirmTotpRequest);
}

/// <summary>Confirms and activates a pending TOTP factor.</summary>
public static class ConfirmTotp
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(ConfirmTotpRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ChallengeId) || request.ChallengeId.Length > 128) return "ChallengeId is invalid.";
        if (request.Code is not { Length: TotpHelper.DefaultDigits } || !request.Code.All(char.IsAsciiDigit)) return "Code must be 6 digits.";
        if (request.EnrollmentToken is { Length: > 128 }) return "EnrollmentToken is invalid.";
        return null;
    }

    /// <summary>Registers the TOTP confirmation endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Mfa/Enrollment/Totp/Confirm", Handle)
            .AllowAnonymous()
            .WithTags("MfaEnrollment")
            .WithSummary("Confirm TOTP enrollment")
            .Produces<EnrollmentCompleteResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
            .Produces<ProblemDetails>(StatusCodes.Status409Conflict);

    /// <summary>Verifies the first TOTP code and activates the factor.</summary>
    /// <param name="request">Confirmation request.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="mfa">MFA challenge service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The activated factor and replacement tokens.</returns>
    /// <response code="200">TOTP enrolled.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Invalid challenge or code.</response>
    /// <response code="403">Step-up or re-authentication required.</response>
    /// <response code="409">Account changed concurrently.</response>
    private static async Task<IResult> Handle(ConfirmTotpRequest request, AuthService auth, MfaChallengeService mfa, CancellationToken ct)
    {
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);

        var (caller, denied) = await auth.ResolveEnrollmentCallerAsync(request.EnrollmentToken, ct);
        if (caller is null) return denied!;

        var challenge = await EnrollmentChallenge.LoadAsync(auth, caller, request.ChallengeId, MfaFactorType.Totp, ct);
        if (challenge?.FactorId is not { } factorId) return AuthResults.InvalidChallenge();
        if (await auth.Challenges.TryBeginAttemptAsync(auth.TenantId, challenge.Id, ct) is null) return AuthResults.InvalidChallenge();

        var user = caller.User;
        var factor = await auth.GetFactorAsync(user.Id, factorId, "Pending", ct);
        if (factor is null) return AuthResults.InvalidChallenge();

        if (!await mfa.VerifyTotpAsync(factor, request.Code, ct))
        {
            await auth.AuditAsync(user.Id, "MfaEnrolled", "Failure", ct, "InvalidCode", MfaFactorType.Totp, factorId, challenge.Ref);
            return AuthResults.InvalidCode();
        }

        if (await auth.Challenges.TryConsumeAsync(auth.TenantId, challenge.Id, ct) is null) return AuthResults.InvalidChallenge();

        await using (var tx = await auth.Db.BeginTransactionAsync(ct))
        {
            if (!await auth.LockUserAsync(user, ct)) return AuthResults.Conflict("The account changed. Sign in again.");
            await auth.Db.ExecuteAsync(
                """
                UPDATE dbo.tbl_ID_MfaFactor SET Status = 'Revoked', RevokedAtUtc = SYSUTCDATETIME()
                WHERE UserId = @UserId AND FactorType = 'Totp' AND Status = 'Active'
                """,
                new { UserId = user.Id }, ct);
            var activated = await auth.Db.ExecuteAsync(
                """
                UPDATE dbo.tbl_ID_MfaFactor SET Status = 'Active', ConfirmedAtUtc = SYSUTCDATETIME(), LastUsedAtUtc = SYSUTCDATETIME()
                WHERE UserId = @UserId AND Id = @Id AND Status = 'Pending'
                """,
                new { UserId = user.Id, Id = factorId }, ct);
            if (activated != 1) return AuthResults.InvalidChallenge();

            await auth.RecordEnrollmentAsync(user, factorId, MfaFactorType.Totp, ct);
            await tx.CommitAsync(ct);
        }

        return await auth.CompleteEnrollmentAsync(caller, MfaFactorType.Totp,
            new FactorOption(factorId, nameof(MfaFactorType.Totp), factor.DisplayName, null), ct);
    }
}

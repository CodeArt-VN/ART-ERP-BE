using System.Net.Mail;
using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.MfaEnrollment;

/// <summary>Request to start email OTP enrollment.</summary>
/// <param name="Email">Email address; defaults to the account email.</param>
/// <param name="EnrollmentToken">Pre-auth token when login requires enrollment.</param>
public sealed record EnrollEmailOtpRequest(string? Email = null, string? EnrollmentToken = null)
{
    /// <summary>Describes the request without revealing the token.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => nameof(EnrollEmailOtpRequest);
}

/// <summary>Request to confirm email OTP enrollment.</summary>
/// <param name="ChallengeId">Challenge returned when enrollment started.</param>
/// <param name="Code">Code received by email.</param>
/// <param name="EnrollmentToken">Pre-auth token when login requires enrollment.</param>
public sealed record ConfirmEmailOtpRequest(string ChallengeId, string Code, string? EnrollmentToken = null)
{
    /// <summary>Describes the request without revealing secrets.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => nameof(ConfirmEmailOtpRequest);
}

/// <summary>Enrolls email OTP after the user proves ownership of the address.</summary>
public static class EnrollEmailOtp
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(EnrollEmailOtpRequest request)
    {
        if (request.Email is not null && !IsEmail(request.Email.Trim())) return "Email is invalid.";
        if (request.EnrollmentToken is { Length: > 128 }) return "EnrollmentToken is invalid.";
        return null;
    }

    /// <summary>Validates a confirmation request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? ValidateConfirm(ConfirmEmailOtpRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ChallengeId) || request.ChallengeId.Length > 128) return "ChallengeId is invalid.";
        if (request.Code is not { Length: OtpService.CodeLength } || !request.Code.All(char.IsAsciiDigit)) return "Code must be 6 digits.";
        if (request.EnrollmentToken is { Length: > 128 }) return "EnrollmentToken is invalid.";
        return null;
    }

    /// <summary>Registers the email OTP enrollment endpoints.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/Identity/Mfa/Enrollment/EmailOtp", Handle)
            .AllowAnonymous()
            .WithTags("MfaEnrollment")
            .WithSummary("Start email OTP enrollment")
            .Produces<EnrollEmailOtpResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
            .Produces<ProblemDetails>(StatusCodes.Status409Conflict)
            .Produces<ProblemDetails>(StatusCodes.Status503ServiceUnavailable);
        app.MapPost("/api/v1/Identity/Mfa/Enrollment/EmailOtp/Confirm", HandleConfirm)
            .AllowAnonymous()
            .WithTags("MfaEnrollment")
            .WithSummary("Confirm email OTP enrollment")
            .Produces<EnrollmentCompleteResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
            .Produces<ProblemDetails>(StatusCodes.Status409Conflict);
    }

    /// <summary>Creates a pending email factor and sends a confirmation code.</summary>
    /// <param name="request">Enrollment request.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="mfa">MFA challenge service.</param>
    /// <param name="otp">OTP service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The confirmation challenge.</returns>
    /// <response code="200">Code sent.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Step-up or re-authentication required.</response>
    /// <response code="503">Email delivery unavailable.</response>
    private static async Task<IResult> Handle(EnrollEmailOtpRequest? request, AuthService auth, MfaChallengeService mfa, OtpService otp, CancellationToken ct)
    {
        request ??= new EnrollEmailOtpRequest();
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);

        var (caller, denied) = await auth.ResolveEnrollmentCallerAsync(request.EnrollmentToken, ct);
        if (caller is null) return denied!;
        if (!otp.IsAvailable) return AuthResults.Unavailable("Email delivery is not configured.");

        var user = caller.User;
        var email = (request.Email ?? user.Email)?.Trim();
        if (email is null || !IsEmail(email)) return AuthResults.BadRequest("Email is required.");
        if (await mfa.DeliveryThrottledAsync(user.Id, ct))
        {
            return AuthResults.Error(StatusCodes.Status429TooManyRequests, "too_many_requests", "Too many verification requests. Try again later.");
        }

        var factorId = Guid.NewGuid();
        await using (var tx = await auth.Db.BeginTransactionAsync(ct))
        {
            if (!await auth.LockUserAsync(user, ct)) return AuthResults.Conflict("The account changed. Sign in again.");
            await auth.Db.ExecuteAsync(
                """
                DELETE FROM dbo.tbl_ID_MfaFactor WHERE UserId = @UserId AND FactorType = 'EmailOtp' AND Status = 'Pending';
                INSERT INTO dbo.tbl_ID_MfaFactor (Id, UserId, FactorType, Status, DisplayName, Destination)
                VALUES (@Id, @UserId, 'EmailOtp', 'Pending', N'Email', @Destination);
                """,
                new { Id = factorId, UserId = user.Id, Destination = email }, ct);
            await tx.CommitAsync(ct);
        }

        var challenge = EnrollmentChallenge.Create(auth, caller, MfaFactorType.EmailOtp, factorId);
        var (code, hash) = otp.Generate(challenge.Id);
        var expires = challenge.CreatedAt.Add(otp.Lifetime);
        challenge = challenge with
        {
            Otp = hash,
            MaxAttempts = otp.MaxAttempts,
            ExpiresAt = expires < challenge.ExpiresAt ? expires : challenge.ExpiresAt
        };
        await auth.Challenges.CreateAsync(challenge, ct);
        await auth.AuditAsync(user.Id, "EnrollmentStarted", "Info", ct, factorType: MfaFactorType.EmailOtp, factorId: factorId, challengeRef: challenge.Ref);

        try
        {
            await otp.SendAsync(new OtpMessage(auth.TenantId, user.Id, OtpChannel.Email, email, code, challenge.ExpiresAt, challenge.Ref), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            await auth.Challenges.RemoveAsync(auth.TenantId, challenge.Id, CancellationToken.None);
            await auth.AuditAsync(user.Id, "MfaEnrolled", "Failure", ct, "DeliveryFailed", MfaFactorType.EmailOtp, factorId, challenge.Ref);
            return AuthResults.Unavailable("The verification code could not be delivered.");
        }

        return AuthResults.Ok(auth.Http, new EnrollEmailOtpResponse(
            challenge.Id,
            factorId,
            MfaChallengeService.MaskEmail(email),
            challenge.ExpiresAt));
    }

    /// <summary>Verifies the emailed code and activates the email factor.</summary>
    /// <param name="request">Confirmation request.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="otp">OTP service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The activated factor and replacement tokens.</returns>
    /// <response code="200">Email OTP enrolled.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Invalid challenge or code.</response>
    /// <response code="403">Step-up or re-authentication required.</response>
    private static async Task<IResult> HandleConfirm(ConfirmEmailOtpRequest request, AuthService auth, OtpService otp, CancellationToken ct)
    {
        if (ValidateConfirm(request) is { } error) return AuthResults.BadRequest(error);

        var (caller, denied) = await auth.ResolveEnrollmentCallerAsync(request.EnrollmentToken, ct);
        if (caller is null) return denied!;

        var challenge = await EnrollmentChallenge.LoadAsync(auth, caller, request.ChallengeId, MfaFactorType.EmailOtp, ct);
        if (challenge?.FactorId is not { } factorId) return AuthResults.InvalidChallenge();

        var attempt = await auth.Challenges.TryBeginAttemptAsync(auth.TenantId, challenge.Id, ct);
        if (attempt is null) return AuthResults.InvalidChallenge();

        var user = caller.User;
        if (!otp.Verify(attempt, request.Code))
        {
            await auth.AuditAsync(user.Id, "MfaEnrolled", "Failure", ct, "InvalidCode", MfaFactorType.EmailOtp, factorId, challenge.Ref);
            return AuthResults.InvalidCode();
        }

        if (await auth.Challenges.TryConsumeAsync(auth.TenantId, challenge.Id, ct) is null) return AuthResults.InvalidChallenge();

        MfaFactor? factor;
        await using (var tx = await auth.Db.BeginTransactionAsync(ct))
        {
            if (!await auth.LockUserAsync(user, ct)) return AuthResults.Conflict("The account changed. Sign in again.");
            factor = await auth.GetFactorAsync(user.Id, factorId, "Pending", ct);
            if (factor is null) return AuthResults.InvalidChallenge();

            await auth.Db.ExecuteAsync(
                """
                UPDATE dbo.tbl_ID_MfaFactor SET Status = 'Revoked', RevokedAtUtc = SYSUTCDATETIME()
                WHERE UserId = @UserId AND FactorType = 'EmailOtp' AND Status = 'Active';
                UPDATE dbo.tbl_ID_MfaFactor SET Status = 'Active', ConfirmedAtUtc = SYSUTCDATETIME(), LastUsedAtUtc = SYSUTCDATETIME()
                WHERE UserId = @UserId AND Id = @Id AND Status = 'Pending';
                UPDATE dbo.tbl_ID_User SET EmailConfirmed = 1
                WHERE Id = @UserId AND Email = @Destination;
                """,
                new { UserId = user.Id, Id = factorId, factor.Destination }, ct);
            await auth.RecordEnrollmentAsync(user, factorId, MfaFactorType.EmailOtp, ct);
            await tx.CommitAsync(ct);
        }

        return await auth.CompleteEnrollmentAsync(caller, MfaFactorType.EmailOtp,
            new FactorOption(factorId, nameof(MfaFactorType.EmailOtp), factor.DisplayName, MfaChallengeService.MaskEmail(factor.Destination)), ct);
    }

    private static bool IsEmail(string value)
        => value.Length is > 3 and <= 256
           && MailAddress.TryCreate(value, out var address)
           && address.Address == value
           && address.Host.Contains('.');
}

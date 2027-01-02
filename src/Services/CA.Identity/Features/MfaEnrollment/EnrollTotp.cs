using System.Security.Cryptography;
using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Challenge = CA.Identity.Infrastructure.MfaChallenge;

namespace CA.Identity.Features.MfaEnrollment;

/// <summary>Request to start TOTP enrollment.</summary>
/// <param name="DisplayName">Optional name of the authenticator.</param>
/// <param name="EnrollmentToken">Pre-auth token when login requires enrollment.</param>
public sealed record EnrollTotpRequest(string? DisplayName = null, string? EnrollmentToken = null)
{
    /// <summary>Describes the request without revealing the token.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => nameof(EnrollTotpRequest);
}

/// <summary>Starts TOTP enrollment with an encrypted pending secret.</summary>
public static class EnrollTotp
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(EnrollTotpRequest request)
    {
        if (request.DisplayName is { Length: > 128 }) return "DisplayName max length is 128.";
        if (request.EnrollmentToken is { Length: > 128 }) return "EnrollmentToken is invalid.";
        return null;
    }

    /// <summary>Registers the TOTP enrollment endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Mfa/Enrollment/Totp", Handle)
            .AllowAnonymous()
            .WithTags("MfaEnrollment")
            .WithSummary("Start TOTP enrollment")
            .Produces<EnrollTotpResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
            .Produces<ProblemDetails>(StatusCodes.Status409Conflict);

    /// <summary>Creates a pending TOTP factor and returns its provisioning data.</summary>
    /// <param name="request">Enrollment request.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="crypto">Envelope encryption.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The secret and otpauth URI.</returns>
    /// <response code="200">Enrollment started.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Step-up or re-authentication required.</response>
    private static async Task<IResult> Handle(EnrollTotpRequest? request, AuthService auth, EnvelopeCrypto crypto, IConfiguration configuration, CancellationToken ct)
    {
        request ??= new EnrollTotpRequest();
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);

        var (caller, denied) = await auth.ResolveEnrollmentCallerAsync(request.EnrollmentToken, ct);
        if (caller is null) return denied!;

        var user = caller.User;
        var factorId = Guid.NewGuid();
        var secret = TotpHelper.GenerateSecret();
        try
        {
            var encrypted = crypto.Encrypt(secret, EnvelopeCrypto.Binding(auth.TenantId, user.Id, factorId, nameof(MfaFactorType.Totp)));
            await using (var tx = await auth.Db.BeginTransactionAsync(ct))
            {
                if (!await auth.LockUserAsync(user, ct)) return AuthResults.Conflict("The account changed. Sign in again.");
                await auth.Db.ExecuteAsync(
                    """
                    DELETE FROM dbo.tbl_ID_MfaFactor WHERE UserId = @UserId AND FactorType = 'Totp' AND Status = 'Pending';
                    INSERT INTO dbo.tbl_ID_MfaFactor (Id, UserId, FactorType, Status, DisplayName, SecretCiphertext, KeyVersion, TotpAlgorithm, TotpDigits, TotpPeriodSeconds)
                    VALUES (@Id, @UserId, 'Totp', 'Pending', @DisplayName, @Ciphertext, @KeyVersion, 'SHA1', @Digits, @Period);
                    """,
                    new
                    {
                        Id = factorId,
                        UserId = user.Id,
                        DisplayName = request.DisplayName?.Trim(),
                        encrypted.Ciphertext,
                        encrypted.KeyVersion,
                        Digits = TotpHelper.DefaultDigits,
                        Period = TotpHelper.DefaultPeriodSeconds
                    }, ct);
                await tx.CommitAsync(ct);
            }

            var challenge = EnrollmentChallenge.Create(auth, caller, MfaFactorType.Totp, factorId);
            await auth.Challenges.CreateAsync(challenge, ct);
            await auth.AuditAsync(user.Id, "EnrollmentStarted", "Info", ct, factorType: MfaFactorType.Totp, factorId: factorId, challengeRef: challenge.Ref);

            var issuer = configuration["Mfa:Totp:Issuer"] is { Length: > 0 } label ? label : "ART-ERP";
            return AuthResults.Ok(auth.Http, new EnrollTotpResponse(
                challenge.Id,
                factorId,
                TotpHelper.ToBase32(secret),
                TotpHelper.BuildOtpAuthUri(secret, issuer, user.UserName),
                challenge.ExpiresAt));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }
}

/// <summary>Enrollment ceremony state shared by the enrollment features.</summary>
internal static class EnrollmentChallenge
{
    public static Challenge Create(AuthService auth, EnrollmentCaller caller, MfaFactorType type, Guid? factorId)
    {
        var now = auth.Now;
        var expires = now.Add(auth.PreAuthLifetime);
        if (caller.Enrollment is { } parent && parent.ExpiresAt < expires) expires = parent.ExpiresAt;
        return new Challenge
        {
            Id = Challenge.NewId(),
            TenantId = auth.TenantId,
            UserId = caller.User.Id,
            Purpose = MfaChallengePurpose.Enrollment,
            SecurityStamp = caller.User.SecurityStamp,
            CreatedAt = now,
            ExpiresAt = expires,
            FactorType = type,
            FactorId = factorId,
            ParentId = caller.Enrollment?.Id,
            SessionId = caller.Session?.SessionId,
            MaxAttempts = auth.MaxAttempts
        };
    }

    public static async Task<Challenge?> LoadAsync(AuthService auth, EnrollmentCaller caller, string id, MfaFactorType type, CancellationToken ct)
    {
        var challenge = await auth.Challenges.GetAsync(auth.TenantId, id, ct);
        return challenge is { Purpose: MfaChallengePurpose.Enrollment }
               && challenge.FactorType == type
               && challenge.UserId == caller.User.Id
               && challenge.SecurityStamp == caller.User.SecurityStamp
               && challenge.ParentId == caller.Enrollment?.Id
               && challenge.SessionId == caller.Session?.SessionId
            ? challenge
            : null;
    }
}

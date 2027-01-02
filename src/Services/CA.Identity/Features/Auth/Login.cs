using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Challenge = CA.Identity.Infrastructure.MfaChallenge;

namespace CA.Identity.Features.Auth;

/// <summary>Credentials for signing in.</summary>
/// <param name="UserName">Login name.</param>
/// <param name="Password">Password.</param>
/// <param name="TrustedDeviceToken">Optional token of a previously trusted device.</param>
public sealed record LoginRequest(string UserName, string Password, string? TrustedDeviceToken = null)
{
    /// <summary>Describes the request without revealing the password.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"LoginRequest {{ UserName = {UserName} }}";
}

/// <summary>Signs a user in with a password and starts MFA when required.</summary>
public static class Login
{
    private static readonly Lazy<string> DummyHash = new(() => PasswordHasher.Hash(Guid.NewGuid().ToString("N")));

    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) || request.UserName.Trim().Length > 256) return "UserName is required and must be at most 256 characters.";
        if (string.IsNullOrEmpty(request.Password) || request.Password.Length > 1024) return "Password is required and must be at most 1024 characters.";
        if (request.TrustedDeviceToken is { Length: > 128 }) return "TrustedDeviceToken is invalid.";
        return null;
    }

    /// <summary>Registers the login endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Auth/Login", Handle)
            .AllowAnonymous()
            .WithTags("Auth")
            .WithSummary("Sign in")
            .Produces<LoginResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status429TooManyRequests)
            .Produces<ProblemDetails>(StatusCodes.Status503ServiceUnavailable);

    /// <summary>Verifies the password and returns either tokens or a pre-auth MFA session.</summary>
    /// <param name="request">Credentials.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="mfa">MFA challenge service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Tokens, or a pre-auth token when MFA is required.</returns>
    /// <response code="200">Password accepted.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Invalid credentials.</response>
    /// <response code="429">Too many requests.</response>
    /// <response code="503">No MFA method is available.</response>
    private static async Task<IResult> Handle(LoginRequest request, AuthService auth, MfaChallengeService mfa, CancellationToken ct)
    {
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);

        var user = await auth.FindUserByNameAsync(request.UserName, ct);
        var valid = PasswordHasher.Verify(request.Password, user?.PasswordHash ?? DummyHash.Value);
        if (user is null || !valid || !user.IsActive || user.IsLockedOut(auth.Now))
        {
            if (user is { IsActive: true } && !valid && !user.IsLockedOut(auth.Now))
            {
                await auth.RecordFailureAsync(user, ct);
            }

            await auth.AuditAsync(user?.Id, "Login", "Failure", ct, "InvalidCredentials");
            return AuthResults.InvalidCredentials();
        }

        var factors = await auth.GetActiveFactorsAsync(user.Id, ct);
        if (factors.Count > 0 && await auth.UseTrustedDeviceAsync(user, request.TrustedDeviceToken, ct))
        {
            var trustedTokens = await auth.StartSessionAsync(user, [AuthMethods.Password, "device", AuthMethods.MultiFactor], AuthLevels.MultiFactor, ct);
            await auth.AuditAsync(user.Id, "Login", "Success", ct, "TrustedDevice");
            return AuthResults.Ok(auth.Http, new LoginResponse(false, false, trustedTokens));
        }

        var tokens = await auth.StartSessionAsync(user, [AuthMethods.Password], AuthLevels.SingleFactor, ct);
        if (factors.Count == 0 && !user.RequiresMfa)
        {
            await auth.AuditAsync(user.Id, "Login", "Success", ct);
            return AuthResults.Ok(auth.Http, new LoginResponse(false, false, tokens));
        }

        var enrollmentRequired = factors.Count == 0;
        var options = await mfa.OptionsAsync(user, factors, ct);
        if (!enrollmentRequired && options.Count == 0)
        {
            await auth.AuditAsync(user.Id, "Login", "Failure", ct, "NoAvailableFactor");
            return AuthResults.Unavailable("No enrolled MFA method is currently available.");
        }

        var now = auth.Now;
        var preAuth = new Challenge
        {
            Id = Challenge.NewId(),
            TenantId = auth.TenantId,
            UserId = user.Id,
            Purpose = MfaChallengePurpose.PreAuth,
            SecurityStamp = user.SecurityStamp,
            CreatedAt = now,
            ExpiresAt = now.Add(auth.PreAuthLifetime),
            CompletedMethods = [AuthMethods.Password],
            EnrollmentRequired = enrollmentRequired,
            MaxAttempts = auth.MaxAttempts * 2
        };
        await auth.Challenges.CreateAsync(preAuth, ct);
        await auth.AuditAsync(user.Id, "Login", "Success", ct, enrollmentRequired ? "EnrollmentRequired" : "MfaPending", challengeRef: preAuth.Ref);

        return AuthResults.Ok(auth.Http, new LoginResponse(true, enrollmentRequired, tokens, preAuth.Id, preAuth.ExpiresAt, options));
    }
}

using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.MfaChallenge;

/// <summary>Request to start an MFA challenge for a pre-auth session.</summary>
/// <param name="PreAuthToken">Pre-auth token returned by login.</param>
/// <param name="FactorType">WebAuthn, Totp, Push, EmailOtp, or RecoveryCode.</param>
/// <param name="FactorId">Optional specific factor.</param>
/// <param name="Origin">Origin for passkeys; defaults to the Origin header.</param>
public sealed record CreateChallengeRequest(string PreAuthToken, string FactorType, Guid? FactorId = null, string? Origin = null)
{
    /// <summary>Describes the request without revealing the token.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"CreateChallengeRequest {{ FactorType = {FactorType} }}";
}

/// <summary>Starts an MFA challenge during login.</summary>
public static class CreateChallenge
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(CreateChallengeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.PreAuthToken) || request.PreAuthToken.Length > 128) return "PreAuthToken is invalid.";
        if (!MfaChallengeService.TryParseFactor(request.FactorType, out _)) return "FactorType is invalid.";
        if (request.Origin is { Length: > 512 }) return "Origin is invalid.";
        return null;
    }

    /// <summary>Registers the create challenge endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Mfa/Challenge/Create", Handle)
            .AllowAnonymous()
            .WithTags("MfaChallenge")
            .WithSummary("Create an MFA challenge")
            .Produces<ChallengeCreateResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
            .Produces<ProblemDetails>(StatusCodes.Status429TooManyRequests)
            .Produces<ProblemDetails>(StatusCodes.Status503ServiceUnavailable);

    /// <summary>Creates a challenge for the selected factor of a pre-auth session.</summary>
    /// <param name="request">Challenge request.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="mfa">MFA challenge service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The challenge identifier and factor-specific data.</returns>
    /// <response code="200">Challenge created.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Invalid pre-auth token.</response>
    /// <response code="403">Origin not allowed.</response>
    /// <response code="429">Too many challenges.</response>
    /// <response code="503">Delivery unavailable.</response>
    private static async Task<IResult> Handle(CreateChallengeRequest request, AuthService auth, MfaChallengeService mfa, CancellationToken ct)
    {
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);
        MfaChallengeService.TryParseFactor(request.FactorType, out var type);

        var parent = await auth.Challenges.GetAsync(auth.TenantId, request.PreAuthToken, ct);
        if (parent is not { Purpose: MfaChallengePurpose.PreAuth, EnrollmentRequired: false }) return AuthResults.InvalidChallenge();

        var user = await auth.LoadChallengeUserAsync(parent, ct);
        if (user is null) return AuthResults.InvalidChallenge();

        var reserved = await mfa.ReserveCreationAsync(parent, ct);
        if (reserved is null)
        {
            return AuthResults.Error(StatusCodes.Status429TooManyRequests, "too_many_challenges", "Too many challenges for this sign-in. Sign in again.");
        }

        return await mfa.CreateAsync(user, type, request.FactorId, request.Origin, reserved, null, ct);
    }
}

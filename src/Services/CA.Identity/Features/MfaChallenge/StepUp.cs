using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.MfaChallenge;

/// <summary>Request to start a step-up challenge for the current session.</summary>
/// <param name="FactorType">WebAuthn, Totp, Push, EmailOtp, or RecoveryCode. Omit to list the available factors.</param>
/// <param name="FactorId">Optional specific factor.</param>
/// <param name="Origin">Origin for passkeys; defaults to the Origin header.</param>
public sealed record StepUpRequest(string? FactorType = null, Guid? FactorId = null, string? Origin = null);

/// <summary>Starts a step-up challenge that is completed through VerifyChallenge.</summary>
public static class StepUp
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(StepUpRequest request)
    {
        if (request.FactorType is not null && !MfaChallengeService.TryParseFactor(request.FactorType, out _)) return "FactorType is invalid.";
        if (request.Origin is { Length: > 512 }) return "Origin is invalid.";
        return null;
    }

    /// <summary>Registers the step-up endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Mfa/Challenge/StepUp", Handle)
            .RequireAuthorization()
            .WithTags("MfaChallenge")
            .WithSummary("Start step-up authentication")
            .Produces<StepUpResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden);

    /// <summary>Lists available factors or creates a step-up challenge bound to the current session.</summary>
    /// <param name="request">Step-up request.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="mfa">MFA challenge service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Available factors or the created challenge.</returns>
    /// <response code="200">Factors listed or challenge created.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">MFA is not enrolled.</response>
    private static async Task<IResult> Handle(StepUpRequest? request, AuthService auth, MfaChallengeService mfa, CancellationToken ct)
    {
        request ??= new StepUpRequest();
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);
        if (await auth.CurrentAsync(ct) is not { } current) return AuthResults.Unauthorized();

        var factors = await auth.GetActiveFactorsAsync(current.User.Id, ct);
        if (factors.Count == 0)
        {
            return AuthResults.Error(StatusCodes.Status403Forbidden, "mfa_not_enrolled", "Enroll an MFA method before using step-up authentication.");
        }

        if (request.FactorType is null)
        {
            return AuthResults.Ok(auth.Http, new StepUpFactorsResponse(await mfa.OptionsAsync(current.User, factors, ct)));
        }

        MfaChallengeService.TryParseFactor(request.FactorType, out var type);
        return await mfa.CreateAsync(current.User, type, request.FactorId, request.Origin, null, current.Context, ct);
    }
}

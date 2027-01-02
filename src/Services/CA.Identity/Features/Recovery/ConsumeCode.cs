using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Challenge = CA.Identity.Infrastructure.MfaChallenge;

namespace CA.Identity.Features.Recovery;

/// <summary>Request to use a recovery code.</summary>
/// <param name="Code">Recovery code.</param>
/// <param name="PreAuthToken">Pre-auth token during login. Omit to step up the current session.</param>
public sealed record ConsumeCodeRequest(string Code, string? PreAuthToken = null)
{
    /// <summary>Describes the request without revealing secrets.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => nameof(ConsumeCodeRequest);
}

/// <summary>Consumes a recovery code to complete login or step-up.</summary>
public static class ConsumeCode
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(ConsumeCodeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 32) return "Code is invalid.";
        if (request.PreAuthToken is { Length: > 128 }) return "PreAuthToken is invalid.";
        return null;
    }

    /// <summary>Registers the consume recovery code endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Mfa/Recovery/Consume", Handle)
            .AllowAnonymous()
            .WithTags("Recovery")
            .WithSummary("Use a recovery code")
            .Produces<TokenResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

    /// <summary>Consumes one recovery code in a transaction and issues tokens.</summary>
    /// <param name="request">Recovery code.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="mfa">MFA challenge service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Issued tokens.</returns>
    /// <response code="200">Code accepted and tokens issued.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Invalid session or code.</response>
    private static async Task<IResult> Handle(ConsumeCodeRequest request, AuthService auth, MfaChallengeService mfa, CancellationToken ct)
    {
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);

        AuthUser? user;
        Challenge? parent = null;
        AuthContext? session = null;
        if (!string.IsNullOrEmpty(request.PreAuthToken))
        {
            parent = await auth.Challenges.GetAsync(auth.TenantId, request.PreAuthToken, ct);
            if (parent is not { Purpose: MfaChallengePurpose.PreAuth, EnrollmentRequired: false }) return AuthResults.InvalidChallenge();
            user = await auth.LoadChallengeUserAsync(parent, ct);
            if (user is null) return AuthResults.InvalidChallenge();
        }
        else
        {
            if (await auth.CurrentAsync(ct) is not { } current) return AuthResults.Unauthorized();
            (user, session) = current;
        }

        if ((await auth.GetActiveFactorsAsync(user.Id, ct)).Count == 0) return AuthResults.InvalidCode();

        var now = auth.Now;
        var challenge = new Challenge
        {
            Id = Challenge.NewId(),
            TenantId = auth.TenantId,
            UserId = user.Id,
            Purpose = parent is null ? MfaChallengePurpose.StepUp : MfaChallengePurpose.Login,
            SecurityStamp = user.SecurityStamp,
            CreatedAt = now,
            ExpiresAt = parent?.ExpiresAt ?? now.Add(auth.ChallengeLifetime),
            FactorType = MfaFactorType.RecoveryCode,
            ParentId = parent?.Id,
            CompletedMethods = parent?.CompletedMethods ?? session!.Methods,
            SessionId = session?.SessionId,
            RequiredAcr = session is null ? null : AuthLevels.StepUp,
            MaxAttempts = 1
        };
        await auth.Challenges.CreateAsync(challenge, ct);
        try
        {
            return await mfa.VerifyAsync(challenge, user, request.Code, null, false, null, ct);
        }
        finally
        {
            await auth.Challenges.RemoveAsync(auth.TenantId, challenge.Id, CancellationToken.None);
        }
    }
}

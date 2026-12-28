using System.Security.Cryptography;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.MfaEnrollment;

/// <summary>Request to start passkey registration.</summary>
/// <param name="Origin">Origin of the client; defaults to the Origin header.</param>
/// <param name="EnrollmentToken">Pre-auth token when login requires enrollment.</param>
public sealed record BeginWebAuthnRequest(string? Origin = null, string? EnrollmentToken = null)
{
    /// <summary>Describes the request without revealing the token.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => nameof(BeginWebAuthnRequest);
}

/// <summary>Starts passkey registration.</summary>
public static class BeginWebAuthn
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(BeginWebAuthnRequest request)
    {
        if (request.Origin is { Length: > 512 }) return "Origin is invalid.";
        if (request.EnrollmentToken is { Length: > 128 }) return "EnrollmentToken is invalid.";
        return null;
    }

    /// <summary>Registers the begin passkey registration endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Mfa/Enrollment/WebAuthn/Begin", Handle)
            .AllowAnonymous()
            .WithTags("MfaEnrollment")
            .WithSummary("Begin passkey registration");

    /// <summary>Creates WebAuthn creation options for an allowed tenant origin.</summary>
    /// <param name="request">Registration request.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="mfa">MFA challenge service.</param>
    /// <param name="webAuthn">WebAuthn helper.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The challenge identifier and creation options.</returns>
    /// <response code="200">Registration started.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Origin not allowed or step-up required.</response>
    private static async Task<IResult> Handle(BeginWebAuthnRequest? request, AuthService auth, MfaChallengeService mfa, WebAuthnHelper webAuthn, CancellationToken ct)
    {
        request ??= new BeginWebAuthnRequest();
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);

        var (caller, denied) = await auth.ResolveEnrollmentCallerAsync(request.EnrollmentToken, ct);
        if (caller is null) return denied!;

        var user = caller.User;
        var existing = (await auth.GetActiveFactorsAsync(user.Id, ct)).Where(f => f.Type == MfaFactorType.WebAuthn).ToList();
        if (existing.Count >= 10) return AuthResults.Conflict("The maximum number of passkeys has been reached.");

        var userHandle = existing.Select(f => f.UserHandle).FirstOrDefault(h => h is not null) ?? RandomNumberGenerator.GetBytes(32);
        var ceremony = webAuthn.Begin(auth.TenantId, mfa.Origin(request.Origin), userHandle);
        if (ceremony is null)
        {
            return AuthResults.Error(StatusCodes.Status403Forbidden, "origin_not_allowed", "This origin is not allowed for passkeys.");
        }

        var challenge = EnrollmentChallenge.Create(auth, caller, MfaFactorType.WebAuthn, null) with { WebAuthn = ceremony, MaxAttempts = 1 };
        await auth.Challenges.CreateAsync(challenge, ct);
        await auth.AuditAsync(user.Id, "EnrollmentStarted", "Info", ct, factorType: MfaFactorType.WebAuthn, challengeRef: challenge.Ref);

        return AuthResults.Ok(auth.Http, new
        {
            challengeId = challenge.Id,
            expiresAt = challenge.ExpiresAt,
            publicKey = new
            {
                challenge = WebAuthnHelper.Encode(ceremony.Challenge),
                rp = new { id = ceremony.RpId, name = webAuthn.RpName },
                user = new { id = WebAuthnHelper.Encode(userHandle), name = user.UserName, displayName = user.UserName },
                pubKeyCredParams = new[]
                {
                    new { type = "public-key", alg = WebAuthnHelper.Es256 },
                    new { type = "public-key", alg = WebAuthnHelper.Rs256 }
                },
                timeout = (int)(challenge.ExpiresAt - challenge.CreatedAt).TotalMilliseconds,
                attestation = "none",
                authenticatorSelection = new
                {
                    residentKey = "preferred",
                    userVerification = webAuthn.RequireUserVerification ? "required" : "preferred"
                },
                excludeCredentials = existing.Where(f => f.RpId == ceremony.RpId).Select(MfaChallengeService.Descriptor).ToArray()
            }
        });
    }
}

using System.Security.Claims;
using CA.DAL;
using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.Auth;

/// <summary>Returns the signed-in user.</summary>
public static class Auth_Me
{
    /// <summary>Registers the me endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/Identity/Auth/me", Handle)
            .RequireAuthorization()
            .WithTags("Auth")
            .WithSummary("Current user")
            .Produces<MeResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

    /// <summary>Returns the current user with roles.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="mfa">MFA challenge service.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The profile.</returns>
    /// <response code="200">Profile loaded.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(IDataAccess db, AuthService auth, MfaChallengeService mfa, HttpContext http, CancellationToken ct)
    {
        var userId = AuthService.UserIdOf(http.User)
            ?? http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? http.User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();
        var me = await BS_Auth.Me(db, userId, ct);
        if (me is null) return Results.Unauthorized();

        var user = await auth.FindUserAsync(userId, ct);
        if (user is null) return Results.Unauthorized();

        var factors = await auth.GetActiveFactorsAsync(user.Id, ct);
        var acr = JwtTokenIssuer.ReadContext(http.User)?.Acr;
        var mfaSatisfied = AuthLevels.Rank(acr) >= AuthLevels.Rank(AuthLevels.MultiFactor);
        var enrollmentRequired = factors.Count == 0 && user.RequiresMfa;
        var mfaRequired = !mfaSatisfied && (user.RequiresMfa || factors.Count > 0);
        IReadOnlyList<FactorOption>? options = null;
        if (mfaRequired && factors.Count > 0)
        {
            options = await mfa.OptionsAsync(user, factors, ct);
        }

        return Results.Ok(me with
        {
            MfaRequired = mfaRequired,
            EnrollmentRequired = enrollmentRequired,
            Factors = options
        });
    }
}

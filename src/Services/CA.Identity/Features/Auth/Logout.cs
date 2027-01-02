using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.Auth;

/// <summary>Logout options.</summary>
/// <param name="RefreshToken">Optional refresh token of the session to end.</param>
/// <param name="AllSessions">Whether to end every session of the user.</param>
public sealed record LogoutRequest(string? RefreshToken = null, bool AllSessions = false)
{
    /// <summary>Describes the request without revealing the token.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"LogoutRequest {{ AllSessions = {AllSessions} }}";
}

/// <summary>Ends the current session or every session of the user.</summary>
public static class Logout
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(LogoutRequest request)
        => request.RefreshToken is { Length: > 128 } ? "RefreshToken is invalid." : null;

    /// <summary>Registers the logout endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Auth/Logout", Handle)
            .RequireAuthorization()
            .WithTags("Auth")
            .WithSummary("Sign out")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

    /// <summary>Revokes the session of the caller.</summary>
    /// <param name="request">Logout options.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>No content.</returns>
    /// <response code="204">Signed out.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    private static async Task<IResult> Handle(LogoutRequest? request, AuthService auth, CancellationToken ct)
    {
        request ??= new LogoutRequest();
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);

        var userId = AuthService.UserIdOf(auth.Http.User);
        var context = JwtTokenIssuer.ReadContext(auth.Http.User);
        if (userId is null || context is null) return AuthResults.Unauthorized();

        if (request.AllSessions)
        {
            await auth.Db.ExecuteAsync(
                "UPDATE dbo.tbl_ID_RefreshToken SET RevokedAtUtc = SYSUTCDATETIME() WHERE UserId = @UserId AND RevokedAtUtc IS NULL",
                new { UserId = userId }, ct);
        }
        else
        {
            await auth.RevokeSessionAsync(context.SessionId, ct);
            if (!string.IsNullOrEmpty(request.RefreshToken))
            {
                var sessionId = await auth.Db.ExecuteScalarAsync<string>(
                    "SELECT SessionId FROM dbo.tbl_ID_RefreshToken WHERE UserId = @UserId AND TokenHash = @Hash",
                    new { UserId = userId, Hash = AuthService.HashToken(request.RefreshToken) }, ct);
                if (sessionId is not null && sessionId != context.SessionId)
                {
                    await auth.RevokeSessionAsync(sessionId, ct);
                }
            }
        }

        await auth.AuditAsync(userId, "Logout", "Success", ct, request.AllSessions ? "AllSessions" : null);
        return Results.NoContent();
    }
}

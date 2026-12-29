using System.Security.Claims;
using CA.DAL;
using CA.Identity.Infrastructure;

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
            .WithSummary("Current user");

    /// <summary>Returns the current user with roles and permissions.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The profile.</returns>
    /// <response code="200">Profile loaded.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(IDataAccess db, HttpContext http, CancellationToken ct)
    {
        var userId = AuthService.UserIdOf(http.User)
            ?? http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? http.User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();
        var me = await BS_Auth.Me(db, userId, ct);
        return me is null ? Results.Unauthorized() : Results.Ok(me);
    }
}

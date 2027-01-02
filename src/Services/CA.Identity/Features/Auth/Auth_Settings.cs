using System.Security.Claims;
using CA.DAL;
using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.Auth;

/// <summary>Returns SYS_UserSetting rows for the signed-in user.</summary>
public static class Auth_Settings
{
    /// <summary>Registers the settings endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/Identity/Auth/settings", Handle)
            .RequireAuthorization()
            .WithTags("Auth")
            .WithSummary("User settings")
            .Produces<IReadOnlyList<UserSettingDto>>()
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

    /// <summary>Returns the current user settings.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The setting rows.</returns>
    /// <response code="200">Settings loaded.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(IDataAccess db, HttpContext http, CancellationToken ct)
    {
        var userId = AuthService.UserIdOf(http.User)
            ?? http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? http.User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();
        return Results.Ok(await BS_Auth.Settings(db, userId, ct));
    }
}

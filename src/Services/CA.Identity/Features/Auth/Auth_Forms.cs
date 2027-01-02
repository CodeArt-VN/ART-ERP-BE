using System.Security.Claims;
using CA.DAL;
using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.Auth;

/// <summary>Returns the Feature rows the signed-in user may open.</summary>
public static class Auth_Forms
{
    /// <summary>Registers the forms endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/Identity/Auth/forms", Handle)
            .RequireAuthorization()
            .WithTags("Auth")
            .WithSummary("Menu forms")
            .Produces<IReadOnlyList<MenuFormDto>>()
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

    /// <summary>Returns the forms visible to the current user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="config">Application configuration.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The visible forms.</returns>
    /// <response code="200">Forms loaded.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(IDataAccess db, HttpContext http, IConfiguration config, CancellationToken ct)
    {
        var userId = AuthService.UserIdOf(http.User)
            ?? http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? http.User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();
        var forms = await BS_Auth.Forms(db, userId, config["HOST_Users"], ct);
        return forms is null ? Results.Unauthorized() : Results.Ok(forms);
    }
}

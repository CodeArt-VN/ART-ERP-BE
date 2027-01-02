using System.Security.Claims;
using CA.DAL;
using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.Auth;

/// <summary>Saves one SYS_UserSetting row for the signed-in user.</summary>
public static class Auth_SettingSave
{
    /// <summary>Registers the save-setting endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Auth/settings", Handle)
            .RequireAuthorization()
            .WithTags("Auth")
            .WithSummary("Save user setting")
            .Produces<UserSettingDto>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

    /// <summary>Saves one setting for the current user.</summary>
    /// <param name="request">Setting payload.</param>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The saved setting.</returns>
    /// <response code="200">Setting saved.</response>
    /// <response code="400">Missing code.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(SaveUserSettingRequest request, IDataAccess db, HttpContext http, CancellationToken ct)
    {
        var userId = AuthService.UserIdOf(http.User)
            ?? http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? http.User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();
        if (string.IsNullOrWhiteSpace(request.Code)) return Results.BadRequest();
        return Results.Ok(await BS_Auth.SaveSetting(db, userId, request, ct));
    }
}

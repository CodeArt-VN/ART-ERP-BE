using System.Security.Claims;
using CA.DAL;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.User;

/// <summary>Changes the signed-in user's password.</summary>
public static class User_ChangePassword
{
    /// <summary>Registers the change-password endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/User/change-password", Handle)
            .RequireAuthorization()
            .WithTags("User")
            .WithSummary("Change password")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorDetailResponse>(StatusCodes.Status400BadRequest);

    /// <summary>Verifies the current password and stores a new hash.</summary>
    /// <param name="request">Old and new passwords.</param>
    /// <param name="db">Data access.</param>
    /// <param name="policy">Password policy.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>No content.</returns>
    /// <response code="204">Password changed.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(PasswordRequest request, IDataAccess db, PasswordPolicy policy, HttpContext http, CancellationToken ct)
    {
        var userId = http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? http.User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();
        var error = await BS_User.ChangePassword(db, policy, userId, request.OldPassword, request.NewPassword, ct);
        return error is not null ? Results.BadRequest(new ErrorDetailResponse(error)) : Results.NoContent();
    }
}

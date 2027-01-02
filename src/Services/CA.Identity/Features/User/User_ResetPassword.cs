using CA.DAL;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.User;

/// <summary>Resets a user password.</summary>
public static class User_ResetPassword
{
    /// <summary>Registers the reset-password endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/User/{id}/reset-password", Handle)
            .RequireAuthorization()
            .WithTags("User")
            .WithSummary("Reset password")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorDetailResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

    /// <summary>Sets a new password and revokes sessions.</summary>
    /// <param name="id">User identifier.</param>
    /// <param name="request">New password.</param>
    /// <param name="db">Data access.</param>
    /// <param name="policy">Password policy.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>No content.</returns>
    /// <response code="204">Password reset.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(string id, PasswordRequest request, IDataAccess db, PasswordPolicy policy, CancellationToken ct)
    {
        var error = await BS_User.ResetPassword(db, policy, id, request.Password, ct);
        if (error == "User was not found.") return Results.NotFound();
        return error is not null ? Results.BadRequest(new ErrorDetailResponse(error)) : Results.NoContent();
    }
}

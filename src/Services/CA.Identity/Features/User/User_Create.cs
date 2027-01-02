using CA.DAL;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.User;

/// <summary>Creates a user.</summary>
public static class User_Create
{
    /// <summary>Registers the create endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/User", Handle)
            .RequireAuthorization()
            .WithTags("User")
            .WithSummary("Create user")
            .Produces<UserDto>(StatusCodes.Status201Created)
            .Produces<ErrorDetailResponse>(StatusCodes.Status400BadRequest);

    /// <summary>Creates a user from the request body.</summary>
    /// <param name="request">Create payload.</param>
    /// <param name="db">Data access.</param>
    /// <param name="policy">Password policy.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created user.</returns>
    /// <response code="201">Created.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(UserWriteRequest request, IDataAccess db, PasswordPolicy policy, HttpContext http, CancellationToken ct)
    {
        var actor = http.User.Identity?.Name ?? "system";
        var (error, user) = await BS_User.Create(db, policy, request, actor, ct);
        return error is not null ? Results.BadRequest(new ErrorDetailResponse(error)) : Results.Created($"/api/v1/Identity/User/{user!.Id}", user);
    }
}

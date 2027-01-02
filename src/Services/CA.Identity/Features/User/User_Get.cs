using CA.DAL;

namespace CA.Identity.Features.User;

/// <summary>Gets one user.</summary>
public static class User_Get
{
    /// <summary>Registers the get endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/Identity/User/{id}", Handle)
            .RequireAuthorization()
            .WithTags("User")
            .WithSummary("Get user")
            .Produces<UserDto>()
            .Produces(StatusCodes.Status404NotFound);

    /// <summary>Returns one user.</summary>
    /// <param name="id">User identifier.</param>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The user or 404.</returns>
    /// <response code="200">User found.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="404">User not found.</response>
    private static async Task<IResult> Handle(string id, IDataAccess db, CancellationToken ct)
    {
        var user = await BS_User.Get(db, id, ct);
        return user is null ? Results.NotFound() : Results.Ok(user);
    }
}

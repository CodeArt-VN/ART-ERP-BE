using CA.DAL;

namespace CA.Identity.Features.User;

/// <summary>Lists users of the current tenant.</summary>
public static class User_List
{
    /// <summary>Registers the list endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/Identity/User", Handle)
            .RequireAuthorization()
            .WithTags("User")
            .WithSummary("List users")
            .Produces<IReadOnlyList<UserDto>>();

    /// <summary>Returns users of the current tenant.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The user list.</returns>
    /// <response code="200">Users listed.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(IDataAccess db, CancellationToken ct)
        => Results.Ok(await BS_User.List(db, ct));
}

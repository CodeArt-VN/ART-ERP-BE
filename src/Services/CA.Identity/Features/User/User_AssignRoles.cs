using CA.DAL;
using CA.Identity.Features.Role;

namespace CA.Identity.Features.User;

/// <summary>Assigns roles to a user.</summary>
public static class User_AssignRoles
{
    /// <summary>Registers the assign-roles endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/User/{id}/roles", Handle)
            .RequireAuthorization()
            .WithTags("User")
            .WithSummary("Assign roles")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorDetailResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

    /// <summary>Replaces the roles of a user.</summary>
    /// <param name="id">User identifier.</param>
    /// <param name="request">Role identifiers.</param>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>No content.</returns>
    /// <response code="204">Roles assigned.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(string id, AssignIdsRequest request, IDataAccess db, HttpContext http, CancellationToken ct)
    {
        var error = await BS_User.AssignRoles(db, id, request.Ids ?? [], http.User.Identity?.Name ?? "system", ct);
        if (error == "User was not found.") return Results.NotFound();
        return error is not null ? Results.BadRequest(new ErrorDetailResponse(error)) : Results.NoContent();
    }
}

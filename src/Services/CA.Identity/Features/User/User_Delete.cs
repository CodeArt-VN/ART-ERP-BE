using System.Security.Claims;
using CA.DAL;

namespace CA.Identity.Features.User;

/// <summary>Deletes a user.</summary>
public static class User_Delete
{
    /// <summary>Registers the delete endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapDelete("/api/v1/Identity/User/{id}", Handle)
            .RequireAuthorization()
            .WithTags("User")
            .WithSummary("Delete user")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorDetailResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

    /// <summary>Soft-deletes a user.</summary>
    /// <param name="id">User identifier.</param>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>No content.</returns>
    /// <response code="204">Deleted.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(string id, IDataAccess db, HttpContext http, CancellationToken ct)
    {
        var actorId = http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? http.User.FindFirst("sub")?.Value;
        var actor = http.User.Identity?.Name ?? "system";
        var error = await BS_User.Delete(db, id, actorId, actor, ct);
        if (error == "User was not found.") return Results.NotFound();
        return error is not null ? Results.BadRequest(new ErrorDetailResponse(error)) : Results.NoContent();
    }
}

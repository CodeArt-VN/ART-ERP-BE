using CA.DAL;

namespace CA.Identity.Features.User;

/// <summary>Updates a user.</summary>
public static class User_Update
{
    /// <summary>Registers the update endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPut("/api/v1/Identity/User/{id}", Handle)
            .RequireAuthorization()
            .WithTags("User")
            .WithSummary("Update user")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorDetailResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

    /// <summary>Updates the sent fields of a user.</summary>
    /// <param name="id">User identifier.</param>
    /// <param name="request">Update payload.</param>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>No content.</returns>
    /// <response code="204">Updated.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(string id, UserWriteRequest request, IDataAccess db, HttpContext http, CancellationToken ct)
    {
        var actor = http.User.Identity?.Name ?? "system";
        var error = await BS_User.Update(db, id, request, actor, ct);
        if (error == "User was not found.") return Results.NotFound();
        return error is not null ? Results.BadRequest(new ErrorDetailResponse(error)) : Results.NoContent();
    }
}

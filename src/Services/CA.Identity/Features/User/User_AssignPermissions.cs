using CA.DAL;
using CA.Identity.Features.RolePermission;

namespace CA.Identity.Features.User;

/// <summary>Assigns Feature grants to a user.</summary>
public static class User_AssignPermissions
{
    /// <summary>Registers the user Feature grant endpoints.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/Identity/User/{id}/permissions", Get)
            .RequireAuthorization()
            .WithTags("User")
            .WithSummary("User Feature grants")
            .Produces<IReadOnlyList<FeatureGrantDto>>()
            .Produces(StatusCodes.Status404NotFound);

        app.MapPost("/api/v1/Identity/User/{id}/permissions", Handle)
            .RequireAuthorization()
            .WithTags("User")
            .WithSummary("Assign user Feature grants")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorDetailResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);
    }

    /// <summary>Returns the Feature grants of a user.</summary>
    /// <param name="id">User identifier.</param>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The grant rows.</returns>
    /// <response code="200">Grants loaded.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="404">User was not found.</response>
    private static async Task<IResult> Get(string id, IDataAccess db, CancellationToken ct)
    {
        var rows = await BS_RolePermission.ListForUser(db, id, ct);
        return rows is null ? Results.NotFound() : Results.Ok(rows);
    }

    /// <summary>Replaces the Feature grants of a user.</summary>
    /// <param name="id">User identifier.</param>
    /// <param name="request">Feature grants.</param>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>No content.</returns>
    /// <response code="204">Grants assigned.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="404">User was not found.</response>
    private static async Task<IResult> Handle(string id, AssignFeatureGrantsRequest request, IDataAccess db, HttpContext http, CancellationToken ct)
    {
        var error = await BS_RolePermission.ReplaceForUser(db, id, request.Grants ?? [], http.User.Identity?.Name ?? "system", ct);
        if (error == "User was not found.") return Results.NotFound();
        return error is not null ? Results.BadRequest(new ErrorDetailResponse(error)) : Results.NoContent();
    }
}

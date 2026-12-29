using CA.DAL;

namespace CA.Identity.Features.Role;

/// <summary>Assigns permissions to a role.</summary>
public static class Role_AssignPermissions
{
    /// <summary>Registers the assign-permissions endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Role/{id:int}/permissions", Handle)
            .RequireAuthorization()
            .WithTags("Role")
            .WithSummary("Assign permissions");

    /// <summary>Replaces the permissions of a role.</summary>
    /// <param name="id">Role identifier.</param>
    /// <param name="request">Permission identifiers.</param>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>No content.</returns>
    /// <response code="204">Permissions assigned.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    private static async Task<IResult> Handle(int id, AssignIdsRequest request, IDataAccess db, HttpContext http, CancellationToken ct)
    {
        var error = await BS_Role.AssignPermissions(db, id, request.Ids ?? [], http.User.Identity?.Name ?? "system", ct);
        if (error == "Role was not found.") return Results.NotFound();
        return error is not null ? Results.BadRequest(new { detail = error }) : Results.NoContent();
    }
}

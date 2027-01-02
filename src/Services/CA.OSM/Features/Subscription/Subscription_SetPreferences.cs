using CA.DAL;
using CA.OSM.Infrastructure.Helpers;
using CA.OSM.Features.Shared;

namespace CA.OSM.Features.Subscription;

/// <summary>Changes the signed-in user's notification preferences.</summary>
public static class Subscription_SetPreferences
{
    /// <summary>Maps PUT /api/v1/OSM/Subscription/Preferences.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPut("/api/v1/OSM/Subscription/Preferences", Handle)
            .RequireAuthorization()
            .WithTags("Subscription")
            .WithSummary("Set notification preferences")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ErrorDetail>(StatusCodes.Status400BadRequest);

    /// <summary>Enables or disables category and channel combinations.</summary>
    /// <param name="request">Changes.</param>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>No content.</returns>
    /// <response code="204">Saved.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(SetPreferencesRequest request, IDataAccess db, HttpContext http, CancellationToken ct)
    {
        if (SqlHelpers.UserIdOf(http.User) is not { } userId) return Results.Unauthorized();
        var error = await BS_Subscription.SetPreferences(db, userId, request, ct);
        return error is null ? Results.NoContent() : Results.BadRequest(new ErrorDetail { Detail = error });
    }
}

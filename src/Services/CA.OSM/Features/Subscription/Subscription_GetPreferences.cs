using CA.DAL;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Subscription;

/// <summary>Reads the signed-in user's notification preferences.</summary>
public static class Subscription_GetPreferences
{
    /// <summary>Maps GET /api/v1/OSM/Subscription/Preferences.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/OSM/Subscription/Preferences", Handle)
            .RequireAuthorization()
            .WithTags("Subscription")
            .WithSummary("Get notification preferences")
            .Produces<PreferencesResponse>();

    /// <summary>Returns stored preferences.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Preferences.</returns>
    /// <response code="200">Loaded.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(IDataAccess db, HttpContext http, CancellationToken ct)
        => SqlHelpers.UserIdOf(http.User) is { } userId
            ? Results.Ok(await BS_Subscription.GetPreferences(db, userId, ct))
            : Results.Unauthorized();
}

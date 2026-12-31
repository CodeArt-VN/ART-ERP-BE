using CA.DAL;

namespace CA.OSM.Features.Subscription;

/// <summary>S2S preference read of one user for CA.OSM.Execution.</summary>
public static class Subscription_GetPreferencesForUser
{
    /// <summary>Maps GET /api/v1/OSM/Subscription/Preferences/{userKey}.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/OSM/Subscription/Preferences/{userKey}", Handle)
            .AllowAnonymous()
            .WithTags("Subscription")
            .WithSummary("Get preferences of one user")
            .Produces<PreferencesResponse>();

    /// <summary>Returns stored preferences.</summary>
    /// <param name="userKey">User key.</param>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Preferences.</returns>
    /// <response code="200">Loaded.</response>
    /// <response code="401">Missing tenant or invalid S2S signature.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(string userKey, IDataAccess db, CancellationToken ct)
        => Results.Ok(await BS_Subscription.GetPreferencesForUser(db, userKey, ct));
}

using CA.DAL;
using CA.OSM.Features.Shared;

namespace CA.OSM.Features.Subscription;

/// <summary>S2S device endpoints for CA.OSM.Execution.</summary>
public static class Subscription_GetDeviceEndpoints
{
    /// <summary>Maps GET /api/v1/OSM/Subscription/DeviceEndpoints.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/OSM/Subscription/DeviceEndpoints", Handle)
            .AllowAnonymous()
            .WithTags("Subscription")
            .WithSummary("List active device endpoints")
            .Produces<DeviceDispatchPage>()
            .Produces<ErrorDetail>(StatusCodes.Status400BadRequest);

    /// <summary>Returns active devices of one user.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="userKey">User key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Devices.</returns>
    /// <response code="200">Loaded.</response>
    /// <response code="400">Missing user key.</response>
    /// <response code="401">Missing tenant or invalid S2S signature.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(IDataAccess db, string? userKey, CancellationToken ct)
    {
        var (page, error) = await BS_Subscription.GetDeviceEndpoints(db, userKey, ct);
        return error is null ? Results.Ok(page) : Results.BadRequest(new ErrorDetail { Detail = error });
    }
}

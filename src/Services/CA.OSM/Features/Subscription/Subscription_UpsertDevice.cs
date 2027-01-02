using CA.DAL;
using CA.OSM.Infrastructure.Helpers;
using CA.OSM.Features.Shared;

namespace CA.OSM.Features.Subscription;

/// <summary>Registers the signed-in user's push device.</summary>
public static class Subscription_UpsertDevice
{
    /// <summary>Maps POST /api/v1/OSM/Subscription/UpsertDevice.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/OSM/Subscription/UpsertDevice", Handle)
            .RequireAuthorization()
            .WithTags("Subscription")
            .WithSummary("Register or revoke a push device")
            .Produces<DeviceResponse>()
            .Produces<ErrorDetail>(StatusCodes.Status400BadRequest);

    /// <summary>Upserts a device token for the current user.</summary>
    /// <param name="request">Device data.</param>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The device.</returns>
    /// <response code="200">Saved.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(UpsertDeviceRequest request, IDataAccess db, HttpContext http, CancellationToken ct)
    {
        if (SqlHelpers.UserIdOf(http.User) is not { } userId) return Results.Unauthorized();
        var (device, error) = await BS_Subscription.UpsertDevice(db, userId, request, ct);
        return device is null ? Results.BadRequest(new ErrorDetail { Detail = error }) : Results.Ok(device);
    }
}

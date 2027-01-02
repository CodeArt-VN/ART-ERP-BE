using CA.DAL;
using CA.OSM.Infrastructure;
using CA.OSM.Features.Shared;

namespace CA.OSM.Features.Subscription;

/// <summary>Receives user contact snapshots from other services.</summary>
public static class Subscription_SyncUsers
{
    /// <summary>Maps POST /api/v1/OSM/Subscription/SyncUsers.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/OSM/Subscription/SyncUsers", Handle)
            .RequireAuthorization(OsmAccess.AdminPolicy)
            .WithTags("Subscription")
            .WithSummary("Sync user contact snapshots")
            .Produces<AffectedResponse>()
            .Produces<ErrorDetail>(StatusCodes.Status400BadRequest);

    /// <summary>Upserts up to 10000 user snapshots.</summary>
    /// <param name="request">Snapshots.</param>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Rows written.</returns>
    /// <response code="200">Saved.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch or missing admin rights.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(SyncUsersRequest request, IDataAccess db, CancellationToken ct)
    {
        var (affected, error) = await BS_Subscription.SyncUsers(db, request, ct);
        return error is null ? Results.Ok(new AffectedResponse(affected)) : Results.BadRequest(new ErrorDetail { Detail = error });
    }
}

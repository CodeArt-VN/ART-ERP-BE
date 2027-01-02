using CA.DAL;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;
using CA.OSM.Features.Shared;

namespace CA.OSM.Features.Campaign;

/// <summary>Control commands for campaigns (Pause, Resume, Stop).</summary>
public static class Campaign_Control
{
    /// <summary>Maps POST /api/v1/OSM/Campaign/{id}/control.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/OSM/Campaign/{id:int}/control", Handle)
            .RequireAuthorization(OsmAccess.ControlPolicy)
            .WithTags("Campaign")
            .WithSummary("Pause, resume or stop a campaign")
            .Produces<ControlResponse>()
            .Produces<ErrorDetail>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

    /// <summary>Applies a control command.</summary>
    /// <param name="id">Campaign id.</param>
    /// <param name="request">Control request with action Pause, Resume or Stop.</param>
    /// <param name="db">Data access.</param>
    /// <param name="redis">Optional Redis publisher.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Result of the control operation.</returns>
    /// <response code="200">Control command accepted.</response>
    /// <response code="400">Invalid control action or campaign state.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Campaign control rights are required.</response>
    /// <response code="404">Unknown campaign.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(
        int id,
        ControlRequest request,
        IDataAccess db,
        ICampaignControlPublisher redis,
        HttpContext http,
        CancellationToken ct)
    {
        var tenantId = http.Request.Headers[RequestTenantContext.HeaderName].FirstOrDefault() ?? string.Empty;
        var (result, status, error) = await BS_Campaign.Control(
            db, id, request, SqlHelpers.ActorOf(http.User), tenantId, redis, ct);
        return status switch
        {
            StatusCodes.Status200OK => Results.Ok(result),
            StatusCodes.Status404NotFound => Results.NotFound(),
            _ => Results.BadRequest(new ErrorDetail { Detail = error })
        };
    }
}

using CA.DAL;
using CA.OSM.Contracts;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;
using CA.OSM.Features.Shared;
using Microsoft.Extensions.Options;

namespace CA.OSM.Features.Internal;

/// <summary>S2S enqueue of a campaign for another service.</summary>
public static class Internal_Enqueue
{
    /// <summary>Maps POST /api/v1/OSM/Internal/Enqueue.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/OSM/Internal/Enqueue", Handle)
            .AllowAnonymous()
            .WithTags("Internal")
            .WithSummary("Enqueue a campaign")
            .Produces<EnqueueAccepted>(StatusCodes.Status202Accepted)
            .Produces<ErrorDetail>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

    /// <summary>Stores the campaign and returns immediately.</summary>
    /// <param name="request">Campaign request.</param>
    /// <param name="db">Data access.</param>
    /// <param name="options">Service options.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The accepted campaign.</returns>
    /// <response code="202">Accepted.</response>
    /// <response code="400">Invalid input or failed preflight.</response>
    /// <response code="401">Missing S2S signature or tenant.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(
        NotificationRequestedEvent request,
        IDataAccess db,
        IOptions<OsmOptions> options,
        HttpContext http,
        CancellationToken ct)
    {
        var tenantId = http.Request.Headers["X-Tenant-Id"].FirstOrDefault() ?? string.Empty;
        var actor = http.Request.Headers["X-Service-Id"].FirstOrDefault() ?? SqlHelpers.ActorOf(http.User);
        var (accepted, error) = await BS_Internal.Enqueue(db, options, request, actor, tenantId, ct);
        return accepted is null
            ? Results.BadRequest(new ErrorDetail { Detail = error })
            : Results.Accepted($"/api/v1/OSM/Campaign/{accepted.CampaignId}/progress", accepted);
    }
}

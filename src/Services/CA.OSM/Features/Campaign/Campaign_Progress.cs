using CA.DAL;
using CA.OSM.Infrastructure;

namespace CA.OSM.Features.Campaign;

/// <summary>Reads campaign progress from the config plane.</summary>
public static class Campaign_Progress
{
    /// <summary>Maps GET /api/v1/OSM/Campaign/{id}/progress.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/OSM/Campaign/{id:int}/progress", Handle)
            .RequireAuthorization(OsmAccess.AdminPolicy)
            .WithTags("Campaign")
            .WithSummary("Get campaign progress")
            .Produces<CampaignProgress>();

    /// <summary>Returns campaign header counters.</summary>
    /// <param name="id">Campaign id.</param>
    /// <param name="db">Data access.</param>
    /// <param name="tenant">Tenant context.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Progress counters.</returns>
    /// <response code="200">Progress loaded.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch or missing admin rights.</response>
    /// <response code="404">Unknown campaign.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(int id, IDataAccess db, ITenantContext tenant, CancellationToken ct)
    {
        tenant.DbRole = DbRole.ReadOnly;
        var progress = await BS_Campaign.Progress(db, id, ct);
        return progress is null ? Results.NotFound() : Results.Ok(progress);
    }
}

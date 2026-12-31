using CA.DAL;
using CA.OSM.Execution.Contracts;
using CA.OSM.Execution.Infrastructure.Workers;

namespace CA.OSM.Execution.Features.Internal;

/// <summary>S2S ingest of a CampaignControl command.</summary>
public static class Internal_Control
{
    /// <summary>Maps POST /api/v1/OSM/Execution/Internal/Control.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/OSM/Execution/Internal/Control", Handle)
            .AllowAnonymous()
            .WithTags("Internal")
            .WithSummary("Ingest a campaign control command")
            .Produces<IngestAccepted>();

    /// <summary>Applies Pause, Resume or Stop.</summary>
    /// <param name="payload">Control payload.</param>
    /// <param name="db">Data access.</param>
    /// <param name="tenants">Tenant registry.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Ingest result.</returns>
    /// <response code="200">Accepted.</response>
    /// <response code="400">Invalid input or unknown campaign.</response>
    /// <response code="401">Missing S2S signature or tenant.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(
        CampaignControlEvent payload,
        IDataAccess db,
        TenantRegistry tenants,
        HttpContext http,
        CancellationToken ct)
    {
        var tenantId = http.Request.Headers["X-Tenant-Id"].FirstOrDefault() ?? string.Empty;
        var (accepted, error) = await BS_Internal.Control(db, tenantId, payload, ct);
        if (accepted is null) return Results.BadRequest(new { detail = error });
        tenants.Observe(tenantId);
        return Results.Ok(accepted);
    }
}

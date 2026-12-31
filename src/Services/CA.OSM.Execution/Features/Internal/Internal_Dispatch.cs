using CA.DAL;
using CA.OSM.Execution.Contracts;
using CA.OSM.Execution.Infrastructure.Workers;

namespace CA.OSM.Execution.Features.Internal;

/// <summary>S2S ingest of a DispatchCampaign command.</summary>
public static class Internal_Dispatch
{
    /// <summary>Maps POST /api/v1/OSM/Execution/Internal/Dispatch.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/OSM/Execution/Internal/Dispatch", Handle)
            .AllowAnonymous()
            .WithTags("Internal")
            .WithSummary("Ingest a campaign dispatch")
            .Produces<IngestAccepted>();

    /// <summary>Creates or updates the execution campaign.</summary>
    /// <param name="payload">Dispatch payload.</param>
    /// <param name="db">Data access.</param>
    /// <param name="tenants">Tenant registry.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Ingest result.</returns>
    /// <response code="200">Accepted.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Missing S2S signature or tenant.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(
        DispatchCampaignEvent payload,
        IDataAccess db,
        TenantRegistry tenants,
        HttpContext http,
        CancellationToken ct)
    {
        var tenantId = http.Request.Headers["X-Tenant-Id"].FirstOrDefault() ?? string.Empty;
        var (accepted, error) = await BS_Internal.Dispatch(db, tenantId, payload, ct);
        if (accepted is null) return Results.BadRequest(new { detail = error });
        tenants.Observe(tenantId);
        return Results.Ok(accepted);
    }
}

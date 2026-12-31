using System.Text.Json;
using CA.DAL;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Campaign;

/// <summary>Streams campaign progress with SSE.</summary>
public static class Campaign_Stream
{
    /// <summary>Maps GET /api/v1/OSM/Campaign/{id}/stream.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/OSM/Campaign/{id:int}/stream", Handle)
            .RequireAuthorization()
            .WithTags("Campaign")
            .WithSummary("Stream campaign progress via SSE")
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

    /// <summary>Streams campaign progress via Server-Sent Events.</summary>
    /// <param name="id">Campaign id.</param>
    /// <param name="db">Data access.</param>
    /// <param name="tenant">Tenant context.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>SSE stream of campaign progress.</returns>
    /// <response code="200">Stream started.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="404">Unknown campaign.</response>
    /// <response code="500">Server error.</response>
    private static async Task Handle(int id, IDataAccess db, ITenantContext tenant, HttpContext http, CancellationToken ct)
    {
        if (SqlHelpers.UserIdOf(http.User) is null)
        {
            http.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var tenantId = http.Request.Headers[RequestTenantContext.HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(tenantId) || !string.Equals(tenant.TenantId, tenantId, StringComparison.OrdinalIgnoreCase))
        {
            http.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        tenant.DbRole = DbRole.ReadOnly;
        var first = await BS_Campaign.StreamSnapshot(db, id, ct);
        if (first is null)
        {
            http.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        http.Response.Headers.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache";
        http.Response.Headers.Connection = "keep-alive";

        await http.Response.WriteAsync($"data: {JsonSerializer.Serialize(first, SqlHelpers.Json)}\n\n", ct);
        await http.Response.Body.FlushAsync(ct);

        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(1000, ct);
                var snapshot = await BS_Campaign.StreamSnapshot(db, id, ct);
                if (snapshot is null) break;
                await http.Response.WriteAsync($"data: {JsonSerializer.Serialize(snapshot, SqlHelpers.Json)}\n\n", ct);
                await http.Response.Body.FlushAsync(ct);
                if (snapshot.ActualState is "Completed" or "Failed" or "Stopped") break;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}

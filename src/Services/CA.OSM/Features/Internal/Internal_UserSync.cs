using CA.DAL;
using CA.OSM.Contracts;
using CA.OSM.Features.Subscription;
using CA.OSM.Features.Shared;

namespace CA.OSM.Features.Internal;

/// <summary>S2S user contact snapshot ingest from CA.Identity or CRM.</summary>
public static class Internal_UserSync
{
    /// <summary>Maps POST /api/v1/OSM/Internal/UserSync.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/OSM/Internal/UserSync", Handle)
            .AllowAnonymous()
            .WithTags("Internal")
            .WithSummary("Sync user contact snapshots")
            .Produces<AffectedResponse>()
            .Produces<ErrorDetail>(StatusCodes.Status400BadRequest);

    /// <summary>Upserts subscriber snapshots.</summary>
    /// <param name="users">User snapshots.</param>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Rows written.</returns>
    /// <response code="200">Saved.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Missing S2S signature or tenant.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(IReadOnlyList<UserSyncEvent> users, IDataAccess db, CancellationToken ct)
    {
        var (affected, error) = await BS_Internal.UserSync(db, users, ct);
        return error is null ? Results.Ok(new AffectedResponse(affected)) : Results.BadRequest(new ErrorDetail { Detail = error });
    }
}

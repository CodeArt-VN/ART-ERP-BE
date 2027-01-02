using CA.DAL;
using CA.OSM.Contracts;
using CA.OSM.Features.Shared;

namespace CA.OSM.Features.Internal;

/// <summary>S2S write of in-app inbox rows from CA.OSM.Execution.</summary>
public static class Internal_InAppInbox
{
    /// <summary>Maps POST /api/v1/OSM/Internal/InAppInbox.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/OSM/Internal/InAppInbox", Handle)
            .AllowAnonymous()
            .WithTags("Internal")
            .WithSummary("Write in-app inbox rows")
            .Produces<InAppInboxAccepted>()
            .Produces<ErrorDetail>(StatusCodes.Status400BadRequest);

    /// <summary>Inserts inbox rows idempotently.</summary>
    /// <param name="items">Inbox rows.</param>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Write result.</returns>
    /// <response code="200">Rows written.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Missing S2S signature or tenant.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(IReadOnlyList<InAppInboxWrite> items, IDataAccess db, CancellationToken ct)
    {
        var (accepted, error) = await BS_Internal.WriteInAppInbox(db, items, ct);
        return accepted is null ? Results.BadRequest(new ErrorDetail { Detail = error }) : Results.Ok(accepted);
    }
}

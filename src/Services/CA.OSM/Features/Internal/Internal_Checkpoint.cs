using CA.DAL;
using CA.OSM.Contracts;

namespace CA.OSM.Features.Internal;

/// <summary>S2S checkpoint ingest from CA.OSM.Execution.</summary>
public static class Internal_Checkpoint
{
    /// <summary>Maps POST /api/v1/OSM/Internal/Checkpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/OSM/Internal/Checkpoint", Handle)
            .AllowAnonymous()
            .WithTags("Internal")
            .WithSummary("Apply an execution checkpoint")
            .Produces<CheckpointAccepted>();

    /// <summary>Updates campaign progress from a checkpoint.</summary>
    /// <param name="checkpoint">Checkpoint payload.</param>
    /// <param name="db">Data access.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Apply result.</returns>
    /// <response code="200">Checkpoint processed.</response>
    /// <response code="401">Missing S2S signature or tenant.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(CampaignCheckpointEvent checkpoint, IDataAccess db, CancellationToken ct)
        => Results.Ok(await BS_Internal.Checkpoint(db, checkpoint, ct));
}

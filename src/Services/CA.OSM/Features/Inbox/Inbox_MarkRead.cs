using CA.DAL;
using CA.OSM.Infrastructure.Helpers;
using CA.OSM.Features.Shared;

namespace CA.OSM.Features.Inbox;

/// <summary>Marks in-app notifications as read.</summary>
public static class Inbox_MarkRead
{
    /// <summary>Maps POST /api/v1/OSM/Inbox/MarkRead.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/OSM/Inbox/MarkRead", Handle)
            .RequireAuthorization()
            .WithTags("Inbox")
            .WithSummary("Mark notifications read")
            .Produces<MarkReadResponse>()
            .Produces<ErrorDetail>(StatusCodes.Status400BadRequest);

    /// <summary>Marks one item or every item up to a watermark.</summary>
    /// <param name="request">Target.</param>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Items changed.</returns>
    /// <response code="200">Updated.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(MarkReadRequest request, IDataAccess db, HttpContext http, CancellationToken ct)
    {
        if (SqlHelpers.UserIdOf(http.User) is not { } userId) return Results.Unauthorized();
        var (updated, error) = await BS_Inbox.MarkRead(db, userId, request, ct);
        return error is null ? Results.Ok(new MarkReadResponse(updated)) : Results.BadRequest(new ErrorDetail { Detail = error });
    }
}

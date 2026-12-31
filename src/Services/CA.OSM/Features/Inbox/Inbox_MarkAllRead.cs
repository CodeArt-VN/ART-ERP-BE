using CA.DAL;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Inbox;

/// <summary>Marks all of the signed-in user's in-app notifications as read.</summary>
public static class Inbox_MarkAllRead
{
    /// <summary>Maps POST /api/v1/OSM/Inbox/MarkAllRead.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/OSM/Inbox/MarkAllRead", Handle)
            .RequireAuthorization()
            .WithTags("Inbox")
            .WithSummary("Mark all notifications read")
            .Produces<MarkReadResponse>();

    /// <summary>Marks every notification received so far as read.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Items changed.</returns>
    /// <response code="200">Updated.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(IDataAccess db, HttpContext http, CancellationToken ct)
        => SqlHelpers.UserIdOf(http.User) is { } userId
            ? Results.Ok(new MarkReadResponse(await BS_Inbox.MarkAllRead(db, userId, ct)))
            : Results.Unauthorized();
}

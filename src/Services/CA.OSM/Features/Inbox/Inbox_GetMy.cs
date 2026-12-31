using CA.DAL;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;
using Microsoft.Extensions.Options;

namespace CA.OSM.Features.Inbox;

/// <summary>Lists the signed-in user's in-app notifications.</summary>
public static class Inbox_GetMy
{
    /// <summary>Maps GET /api/v1/OSM/Inbox/My.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/OSM/Inbox/My", Handle)
            .RequireAuthorization()
            .WithTags("Inbox")
            .WithSummary("List my notifications")
            .Produces<InboxPage>();

    /// <summary>Returns a keyset page of notifications and the unread count.</summary>
    /// <param name="beforeId">Cursor from the previous page.</param>
    /// <param name="limit">Page size, default 20, max 100.</param>
    /// <param name="unreadOnly">Only unread items.</param>
    /// <param name="db">Data access.</param>
    /// <param name="options">Service options.</param>
    /// <param name="http">Current request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The page.</returns>
    /// <response code="200">Loaded.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(long? beforeId, int? limit, bool? unreadOnly, IDataAccess db, IOptions<OsmOptions> options, HttpContext http, CancellationToken ct)
        => SqlHelpers.UserIdOf(http.User) is { } userId
            ? Results.Ok(await BS_Inbox.GetMy(db, userId, beforeId, limit, unreadOnly ?? false, options.Value.UnreadCountCacheSeconds, ct))
            : Results.Unauthorized();
}

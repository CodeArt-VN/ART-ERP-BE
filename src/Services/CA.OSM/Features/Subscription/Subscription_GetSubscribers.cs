using CA.DAL;

namespace CA.OSM.Features.Subscription;

/// <summary>S2S page of subscribers for CA.OSM.Execution.</summary>
public static class Subscription_GetSubscribers
{
    /// <summary>Maps GET /api/v1/OSM/Subscription/Subscribers.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/OSM/Subscription/Subscribers", Handle)
            .AllowAnonymous()
            .WithTags("Subscription")
            .WithSummary("List subscribers for execution")
            .Produces<SubscriberDispatchPage>();

    /// <summary>Returns one subscriber page.</summary>
    /// <param name="db">Data access.</param>
    /// <param name="audienceType">Audience type.</param>
    /// <param name="audienceJson">Audience JSON.</param>
    /// <param name="cursor">Exclusive cursor.</param>
    /// <param name="from">Inclusive start id.</param>
    /// <param name="to">Inclusive end id.</param>
    /// <param name="limit">Page size.</param>
    /// <param name="idCategory">Category id.</param>
    /// <param name="channel">Channel code.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The page.</returns>
    /// <response code="200">Loaded.</response>
    /// <response code="401">Missing tenant or invalid S2S signature.</response>
    /// <response code="403">Tenant mismatch.</response>
    /// <response code="500">Server error.</response>
    private static async Task<IResult> Handle(
        IDataAccess db,
        byte? audienceType,
        string? audienceJson,
        string? cursor,
        string? from,
        string? to,
        int? limit,
        int? idCategory,
        string? channel,
        CancellationToken ct)
        => Results.Ok(await BS_Subscription.GetSubscribers(
            db, audienceType ?? 2, audienceJson, cursor, from, to, limit ?? 5000, idCategory ?? 0, channel, ct));
}

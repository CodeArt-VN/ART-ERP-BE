using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CA.DAL.Examples;

/// <summary>Request to list active items.</summary>
/// <param name="Uom">Optional unit of measure filter.</param>
public sealed record ListActiveItemsRequest(string? Uom);

/// <summary>Item row returned by <see cref="ListActiveItems"/>.</summary>
/// <param name="Id">Item id.</param>
/// <param name="Code">Item code.</param>
/// <param name="Name">Item name.</param>
public sealed record ActiveItemDto(int Id, string Code, string Name);

/// <summary>Sample Vertical Slice using the read replica and the tenant query cache. Not mapped.</summary>
public static class ListActiveItems
{
    /// <summary>Validates request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(ListActiveItemsRequest request)
        => request.Uom is { Length: > 32 } ? "Uom max length is 32." : null;

    /// <summary>Registers the sample endpoint.</summary>
    /// <param name="app">Endpoint route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/samples/items", Handle).RequireAuthorization();

    /// <summary>Lists active items from the read replica through the tenant cache.</summary>
    /// <param name="request">Filter.</param>
    /// <param name="db">Data access.</param>
    /// <param name="tenant">Current tenant.</param>
    /// <param name="cancellationToken">Request cancellation token.</param>
    /// <returns>Active items.</returns>
    /// <response code="200">Items.</response>
    /// <response code="400">Invalid input.</response>
    private static async Task<IResult> Handle(
        [AsParameters] ListActiveItemsRequest request,
        IDataAccess db,
        ITenantContext tenant,
        CancellationToken cancellationToken)
    {
        if (Validate(request) is { } error)
        {
            return Results.BadRequest(new { error });
        }

        var items = await db.QueryCachedAsync<ActiveItemDto>(
            $"item:active:{request.Uom}",
            """
            SELECT Id, Code, Name FROM md.Item
            WHERE TenantId = @TenantId AND IsActive = 1 AND (@Uom IS NULL OR Uom = @Uom)
            ORDER BY Code;
            """,
            new { tenant.TenantId, request.Uom },
            ttl: TimeSpan.FromMinutes(5),
            role: DbRole.ReadOnly,
            cancellationToken: cancellationToken);

        return Results.Ok(items);
    }
}

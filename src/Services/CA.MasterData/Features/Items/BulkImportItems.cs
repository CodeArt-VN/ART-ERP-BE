using CA.DAL;

namespace CA.MasterData.Features.Items;

/// <summary>Request to bulk import items.</summary>
public sealed record BulkImportItemsRequest(IReadOnlyList<CreateItemRequest> Items);

/// <summary>Raw row model for bulk inserting item records.</summary>
internal sealed class ItemBulkRow
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Uom { get; set; }
    public bool IsActive { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime ModifiedDate { get; set; }
}

public static class BulkImportItems
{
    /// <summary>Maximum number of rows allowed per bulk import request.</summary>
    public const int MaxRows = 5000;

    /// <summary>Validates a bulk import items request.</summary>
    public static string? Validate(BulkImportItemsRequest request)
    {
        if (request.Items is null || request.Items.Count == 0) return "Items is required.";
        if (request.Items.Count > MaxRows) return $"Items max count is {MaxRows}.";
        for (var i = 0; i < request.Items.Count; i++)
        {
            var error = CreateItem.Validate(request.Items[i]);
            if (error is not null) return $"Items[{i}]: {error}";
        }

        return null;
    }

    /// <summary>Registers the bulk import items endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        var ep = app.MapPost("/api/v1/MasterData/Items/bulk", Handle).RequireAuthorization();
        ep.WithOpenApi(op => { op.Summary = "Bulk import items"; return op; });
    }

    /// <summary>Handles bulk import of multiple items in a single request.</summary>
    private static async Task<IResult> Handle(
        BulkImportItemsRequest request,
        IDataAccess db,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var error = Validate(request);
        if (error is not null) return Results.BadRequest(new { error });

        var user = http.User.Identity?.Name ?? "system";
        var now = DateTime.UtcNow;
        var rows = request.Items.Select(item => new ItemBulkRow
        {
            Code = item.Code.Trim(),
            Name = item.Name.Trim(),
            Uom = string.IsNullOrWhiteSpace(item.Uom) ? null : item.Uom.Trim(),
            IsActive = item.IsActive,
            CreatedBy = user,
            CreatedDate = now,
            ModifiedBy = user,
            ModifiedDate = now
        }).ToList();

        var inserted = await db.BulkInsertAsync(
            "md.Item",
            rows,
            columns: ["Code", "Name", "Uom", "IsActive", "CreatedBy", "CreatedDate", "ModifiedBy", "ModifiedDate"],
            cancellationToken: cancellationToken);

        return Results.Ok(new { inserted });
    }
}

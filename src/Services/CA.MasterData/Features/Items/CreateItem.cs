using CA.DAL;

namespace CA.MasterData.Features.Items;

/// <summary>Request to create a new item in the master data catalog.</summary>
/// <param name="Code">Item code (required, max 64 characters).</param>
/// <param name="Name">Item name (required, max 256 characters).</param>
/// <param name="Uom">Unit of measure (optional, max 32 characters).</param>
/// <param name="IsActive">Whether the item is active (default: true).</param>
public sealed record CreateItemRequest(string Code, string Name, string? Uom, bool IsActive = true);

public static class CreateItem
{
    /// <summary>Validates a create item request.</summary>
    public static string? Validate(CreateItemRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code)) return "Code is required.";
        if (request.Code.Trim().Length > 64) return "Code max length is 64.";
        if (string.IsNullOrWhiteSpace(request.Name)) return "Name is required.";
        if (request.Name.Trim().Length > 256) return "Name max length is 256.";
        if (request.Uom is { Length: > 32 }) return "Uom max length is 32.";
        return null;
    }

    /// <summary>Registers the create item endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        var ep = app.MapPost("/api/v1/MasterData/Items", Handle).RequireAuthorization();
        ep.WithOpenApi(op => { op.Summary = "Create item"; return op; });
    }

    /// <summary>Handles creating a new item in the master data catalog.</summary>
    private static async Task<IResult> Handle(
        CreateItemRequest request,
        IDataAccess db,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var error = Validate(request);
        if (error is not null) return Results.BadRequest(new { error });

        var user = http.User.Identity?.Name ?? "system";
        var id = await db.ExecuteScalarAsync<int>(
            """
            INSERT INTO md.Item (Code, Name, Uom, IsActive, CreatedBy, CreatedDate, ModifiedBy, ModifiedDate)
            OUTPUT INSERTED.Id
            VALUES (@Code, @Name, @Uom, @IsActive, @User, @Now, @User, @Now);
            """,
            new
            {
                Code = request.Code.Trim(),
                Name = request.Name.Trim(),
                Uom = string.IsNullOrWhiteSpace(request.Uom) ? null : request.Uom.Trim(),
                request.IsActive,
                User = user,
                Now = DateTime.UtcNow
            },
            cancellationToken);

        return Results.Created($"/api/v1/MasterData/Items/{id}", new { Id = id });
    }
}

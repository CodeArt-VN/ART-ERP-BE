using System.Text.Json;
using CA.DAL;
using CA.MasterData.Contracts;

namespace CA.MasterData.Features.Partners;

/// <summary>Request to create a new business partner.</summary>
/// <param name="Code">Partner code (required, max 64 characters).</param>
/// <param name="Name">Partner name (required, max 256 characters).</param>
/// <param name="IsCustomer">Whether this partner is a customer.</param>
/// <param name="IsVendor">Whether this partner is a vendor.</param>
/// <param name="IsCarrier">Whether this partner is a carrier.</param>
public sealed record CreatePartnerRequest(
    string Code,
    string Name,
    bool IsCustomer,
    bool IsVendor,
    bool IsCarrier);

public static class CreatePartner
{
    /// <summary>Validates a create partner request.</summary>
    public static string? Validate(CreatePartnerRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code)) return "Code is required.";
        if (request.Code.Trim().Length > 64) return "Code max length is 64.";
        if (string.IsNullOrWhiteSpace(request.Name)) return "Name is required.";
        if (request.Name.Trim().Length > 256) return "Name max length is 256.";
        if (!request.IsCustomer && !request.IsVendor && !request.IsCarrier)
            return "At least one role is required: IsCustomer, IsVendor, IsCarrier.";
        return null;
    }

    /// <summary>Registers the create partner endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        var ep = app.MapPost("/api/v1/MasterData/Partners", Handle).RequireAuthorization();
        ep.WithOpenApi(op => { op.Summary = "Create partner"; return op; });
    }

    /// <summary>Handles creating a new business partner with outbox event publishing.</summary>
    private static async Task<IResult> Handle(
        CreatePartnerRequest request,
        IDataAccess db,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var error = Validate(request);
        if (error is not null) return Results.BadRequest(new { error });

        var user = http.User.Identity?.Name ?? "system";
        var now = DateTime.UtcNow;
        var code = request.Code.Trim();
        var name = request.Name.Trim();

        await using var tx = await db.BeginTransactionAsync(cancellationToken);
        var id = await db.ExecuteScalarAsync<int>(
            """
            INSERT INTO md.BusinessPartner
                (Code, Name, IsCustomer, IsVendor, IsCarrier, CreatedBy, CreatedDate, ModifiedBy, ModifiedDate)
            OUTPUT INSERTED.Id
            VALUES (@Code, @Name, @IsCustomer, @IsVendor, @IsCarrier, @User, @Now, @User, @Now);
            """,
            new
            {
                Code = code,
                Name = name,
                request.IsCustomer,
                request.IsVendor,
                request.IsCarrier,
                User = user,
                Now = now
            },
            cancellationToken);

        var payload = JsonSerializer.Serialize(new PartnerUpdatedV1(
            id, code, name, request.IsCustomer, request.IsVendor, request.IsCarrier, now));
        await db.ExecuteAsync(
            """
            INSERT INTO md.OutboxMessage (Id, Type, Payload, OccurredAtUtc)
            VALUES (@Id, @Type, @Payload, @OccurredAtUtc);
            """,
            new
            {
                Id = Guid.NewGuid(),
                Type = "PartnerUpdated.v1",
                Payload = payload,
                OccurredAtUtc = now
            },
            cancellationToken);
        await tx.CommitAsync(cancellationToken);

        return Results.Created($"/api/v1/MasterData/Partners/{id}", new { Id = id });
    }
}

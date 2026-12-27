using System.Text.Json;
using CA.CRM.Contracts;
using CA.DAL;

namespace CA.CRM.Features.Leads;

/// <summary>Request to win a lead with optional amount.</summary>
/// <param name="Amount">Final deal amount (optional, must be >= 0 if provided).</param>
public sealed record WinLeadRequest(decimal? Amount);

/// <summary>Row model for reading lead data from the database.</summary>
internal sealed class LeadRow
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public int? PartnerId { get; set; }
}

public static class WinLead
{
    /// <summary>Validates a win lead request.</summary>
    public static string? Validate(int leadId, WinLeadRequest? request)
    {
        if (leadId <= 0) return "LeadId is required.";
        if (request?.Amount is < 0) return "Amount cannot be negative.";
        return null;
    }

    /// <summary>Registers the win lead endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        var ep = app.MapPost("/api/v1/CRM/Leads/{id:int}/win", Handle).RequireAuthorization();
        ep.WithOpenApi();
    }

    /// <summary>Handles marking a lead as Won and emitting LeadWonEvent via outbox pattern.</summary>
    private static async Task<IResult> Handle(
        int id,
        WinLeadRequest? request,
        IDataAccess db,
        CancellationToken cancellationToken)
    {
        request ??= new WinLeadRequest(null);
        var error = Validate(id, request);
        if (error is not null) return Results.BadRequest(new { error });

        var now = DateTime.UtcNow;
        await using var tx = await db.BeginTransactionAsync(cancellationToken);
        var lead = await db.QueryFirstOrDefaultAsync<LeadRow>(
            "SELECT Id, Name, Status, Amount, PartnerId FROM crm.Lead WHERE Id = @Id;",
            new { Id = id },
            cancellationToken);
        if (lead is null)
        {
            await tx.RollbackAsync(cancellationToken);
            return Results.NotFound();
        }

        if (string.Equals(lead.Status, "Won", StringComparison.OrdinalIgnoreCase))
        {
            await tx.RollbackAsync(cancellationToken);
            return Results.Conflict(new { error = "Lead is already Won." });
        }

        var amount = request.Amount ?? lead.Amount;
        var updated = await db.ExecuteAsync(
            """
            UPDATE crm.Lead
            SET Status = N'Won', Amount = @Amount, ModifiedDate = @Now
            WHERE Id = @Id AND Status <> N'Won';
            """,
            new { Id = id, Amount = amount, Now = now },
            cancellationToken);
        if (updated == 0)
        {
            await tx.RollbackAsync(cancellationToken);
            return Results.Conflict(new { error = "Lead is already Won." });
        }

        var payload = JsonSerializer.Serialize(new LeadWonEvent(lead.Id, lead.Name, amount, lead.PartnerId, now));
        await db.ExecuteAsync(
            """
            INSERT INTO crm.OutboxMessage (Id, Type, Payload, OccurredAtUtc)
            VALUES (@OutboxId, @Type, @Payload, @OccurredAtUtc);
            """,
            new
            {
                OutboxId = Guid.NewGuid(),
                Type = "LeadWonEvent",
                Payload = payload,
                OccurredAtUtc = now
            },
            cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return Results.Ok(new { lead.Id, Status = "Won", Amount = amount });
    }
}

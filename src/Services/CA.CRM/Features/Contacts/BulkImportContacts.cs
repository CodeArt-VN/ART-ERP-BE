using CA.DAL;

namespace CA.CRM.Features.Contacts;

/// <summary>Request to import a single contact.</summary>
/// <param name="Name">Contact full name (required, max 256 characters).</param>
/// <param name="Email">Contact email address (optional, max 256 characters).</param>
/// <param name="Phone">Contact phone number (optional, max 64 characters).</param>
/// <param name="PartnerId">Related partner ID (optional, must be positive if provided).</param>
public sealed record ImportContactRequest(string Name, string? Email, string? Phone, int? PartnerId);

/// <summary>Request to bulk import contacts.</summary>
/// <param name="Contacts">List of contact records to import (required, max 5000 rows).</param>
public sealed record BulkImportContactsRequest(IReadOnlyList<ImportContactRequest> Contacts);

/// <summary>Raw row model for bulk inserting contact records.</summary>
internal sealed class ContactBulkRow
{
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public int? PartnerId { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public string ModifiedBy { get; set; } = string.Empty;
    public DateTime ModifiedDate { get; set; }
}

public static class BulkImportContacts
{
    /// <summary>Maximum number of rows allowed per bulk import request.</summary>
    public const int MaxRows = 5000;

    /// <summary>Validates a single contact import request.</summary>
    public static string? Validate(ImportContactRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return "Name is required.";
        if (request.Name.Trim().Length > 256) return "Name max length is 256.";
        if (request.Email is { Length: > 256 }) return "Email max length is 256.";
        if (request.Phone is { Length: > 64 }) return "Phone max length is 64.";
        if (request.PartnerId is <= 0) return "PartnerId must be positive when provided.";
        return null;
    }

    /// <summary>Validates a bulk import contacts request.</summary>
    public static string? Validate(BulkImportContactsRequest request)
    {
        if (request.Contacts is null || request.Contacts.Count == 0) return "Contacts is required.";
        if (request.Contacts.Count > MaxRows) return $"Contacts max count is {MaxRows}.";
        for (var i = 0; i < request.Contacts.Count; i++)
        {
            var error = Validate(request.Contacts[i]);
            if (error is not null) return $"Contacts[{i}]: {error}";
        }

        return null;
    }

    /// <summary>Registers the bulk import contacts endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        var ep = app.MapPost("/api/v1/CRM/Contacts/bulk", Handle).RequireAuthorization();
        ep.WithOpenApi();
    }

    /// <summary>Handles bulk import of multiple contacts in a single request.</summary>
    private static async Task<IResult> Handle(
        BulkImportContactsRequest request,
        IDataAccess db,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var error = Validate(request);
        if (error is not null) return Results.BadRequest(new { error });

        var user = http.User.Identity?.Name ?? "system";
        var now = DateTime.UtcNow;
        var rows = request.Contacts.Select(contact => new ContactBulkRow
        {
            Name = contact.Name.Trim(),
            Email = string.IsNullOrWhiteSpace(contact.Email) ? null : contact.Email.Trim(),
            Phone = string.IsNullOrWhiteSpace(contact.Phone) ? null : contact.Phone.Trim(),
            PartnerId = contact.PartnerId,
            CreatedBy = user,
            CreatedDate = now,
            ModifiedBy = user,
            ModifiedDate = now
        }).ToList();

        var inserted = await db.BulkInsertAsync(
            "crm.Contact",
            rows,
            columns: ["Name", "Email", "Phone", "PartnerId", "CreatedBy", "CreatedDate", "ModifiedBy", "ModifiedDate"],
            cancellationToken: cancellationToken);

        return Results.Ok(new { inserted });
    }
}

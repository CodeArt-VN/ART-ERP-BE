using CA.DAL;

namespace CA.PM.Features.Projects;

/// <summary>Request to create a new project.</summary>
/// <param name="Code">Project code (required, max 64 characters).</param>
/// <param name="Name">Project name (required, max 256 characters).</param>
/// <param name="PartnerId">Related partner ID (optional, must be positive if provided).</param>
/// <param name="PartnerName">Partner display name (optional, max 256 characters).</param>
public sealed record CreateProjectRequest(string Code, string Name, int? PartnerId, string? PartnerName);

public static class CreateProject
{
    /// <summary>Validates a create project request.</summary>
    public static string? Validate(CreateProjectRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code)) return "Code is required.";
        if (request.Code.Trim().Length > 64) return "Code max length is 64.";
        if (string.IsNullOrWhiteSpace(request.Name)) return "Name is required.";
        if (request.Name.Trim().Length > 256) return "Name max length is 256.";
        if (request.PartnerId is <= 0) return "PartnerId must be positive when provided.";
        if (request.PartnerName is { Length: > 256 }) return "PartnerName max length is 256.";
        return null;
    }

    /// <summary>Registers the create project endpoint.</summary>
    public static void Map(IEndpointRouteBuilder app)
    {
        var ep = app.MapPost("/api/v1/PM/Projects", Handle).RequireAuthorization();
        ep.WithOpenApi();
    }

    /// <summary>Handles creating a new project in the PM system.</summary>
    private static async Task<IResult> Handle(
        CreateProjectRequest request,
        IDataAccess db,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var error = Validate(request);
        if (error is not null) return Results.BadRequest(new { error });

        var user = http.User.Identity?.Name ?? "system";
        var now = DateTime.UtcNow;
        var id = await db.ExecuteScalarAsync<int>(
            """
            INSERT INTO pm.Project
                (Code, Name, PartnerId, PartnerName, CreatedBy, CreatedDate, ModifiedBy, ModifiedDate)
            OUTPUT INSERTED.Id
            VALUES (@Code, @Name, @PartnerId, @PartnerName, @User, @Now, @User, @Now);
            """,
            new
            {
                Code = request.Code.Trim(),
                Name = request.Name.Trim(),
                request.PartnerId,
                PartnerName = string.IsNullOrWhiteSpace(request.PartnerName) ? null : request.PartnerName.Trim(),
                User = user,
                Now = now
            },
            cancellationToken);

        return Results.Created($"/api/v1/PM/Projects/{id}", new { Id = id });
    }
}

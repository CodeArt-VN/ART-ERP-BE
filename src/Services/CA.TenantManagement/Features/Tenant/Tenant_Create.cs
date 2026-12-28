namespace CA.TenantManagement.Features.Tenant;

/// <summary>Create a new tenant.</summary>
public static class Tenant_Create
{
    /// <summary>Maps POST /api/v1/TENANT/Tenant.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/TENANT/Tenant", BS_Tenant.Create)
            .RequireAuthorization()
            .WithTags("Tenant");
}

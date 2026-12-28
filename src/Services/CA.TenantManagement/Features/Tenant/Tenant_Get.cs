namespace CA.TenantManagement.Features.Tenant;

/// <summary>Get a single tenant by ID.</summary>
public static class Tenant_Get
{
    /// <summary>Maps GET /api/v1/TENANT/Tenant/{id:int}.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/TENANT/Tenant/{id:int}", BS_Tenant.Get)
            .RequireAuthorization()
            .WithTags("Tenant");
}

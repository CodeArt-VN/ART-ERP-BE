namespace CA.TenantManagement.Features.Tenant;

/// <summary>List tenants with optional keyword, status and plan filters.</summary>
public static class Tenant_List
{
    /// <summary>Maps GET /api/v1/TENANT/Tenant.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/TENANT/Tenant", BS_Tenant.List)
            .RequireAuthorization()
            .WithTags("Tenant");
}

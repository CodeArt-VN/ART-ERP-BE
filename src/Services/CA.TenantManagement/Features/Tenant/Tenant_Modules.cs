namespace CA.TenantManagement.Features.Tenant;

/// <summary>Set the complete list of modules for a tenant (replaces existing).</summary>
public static class Tenant_Modules
{
    /// <summary>Maps PUT /api/v1/TENANT/Tenant/{id:int}/Modules.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPut("/api/v1/TENANT/Tenant/{id:int}/Modules", BS_Tenant.Modules)
            .RequireAuthorization()
            .WithTags("Tenant");
}

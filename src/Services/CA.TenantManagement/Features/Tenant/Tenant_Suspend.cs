namespace CA.TenantManagement.Features.Tenant;

/// <summary>Suspend a tenant (deactivate).</summary>
public static class Tenant_Suspend
{
    /// <summary>Maps POST /api/v1/TENANT/Tenant/{id:int}/Suspend.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/TENANT/Tenant/{id:int}/Suspend", BS_Tenant.Suspend)
            .RequireAuthorization()
            .WithTags("Tenant");
}

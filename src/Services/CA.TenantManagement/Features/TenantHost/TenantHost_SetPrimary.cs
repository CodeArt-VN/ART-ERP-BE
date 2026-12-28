namespace CA.TenantManagement.Features.TenantHost;

/// <summary>Set a host as the primary host for a tenant.</summary>
public static class TenantHost_SetPrimary
{
    /// <summary>Maps POST /api/v1/TENANT/Tenant/{id:int}/Host/{hostId:int}/Primary.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/TENANT/Tenant/{id:int}/Host/{hostId:int}/Primary", BS_TenantHost.SetPrimary)
            .RequireAuthorization()
            .WithTags("TenantHost");
}

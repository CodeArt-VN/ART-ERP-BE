namespace CA.TenantManagement.Features.TenantHost;

/// <summary>Verify a host for a tenant asynchronously.</summary>
public static class TenantHost_Verify
{
    /// <summary>Maps POST /api/v1/TENANT/Tenant/{id:int}/Host/{hostId:int}/Verify.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/TENANT/Tenant/{id:int}/Host/{hostId:int}/Verify", BS_TenantHost.Verify)
            .RequireAuthorization()
            .WithTags("TenantHost");
}

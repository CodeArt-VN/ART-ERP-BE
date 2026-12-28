namespace CA.TenantManagement.Features.TenantHost;

/// <summary>Remove a host from a tenant.</summary>
public static class TenantHost_Remove
{
    /// <summary>Maps POST /api/v1/TENANT/Tenant/{id:int}/Host/{hostId:int}/Remove.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/TENANT/Tenant/{id:int}/Host/{hostId:int}/Remove", BS_TenantHost.Remove)
            .RequireAuthorization()
            .WithTags("TenantHost");
}

namespace CA.TenantManagement.Features.TenantHost;

/// <summary>Add a new host to a tenant.</summary>
public static class TenantHost_Add
{
    /// <summary>Maps POST /api/v1/TENANT/Tenant/{id:int}/Host.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/TENANT/Tenant/{id:int}/Host", BS_TenantHost.Add)
            .RequireAuthorization()
            .WithTags("TenantHost");
}

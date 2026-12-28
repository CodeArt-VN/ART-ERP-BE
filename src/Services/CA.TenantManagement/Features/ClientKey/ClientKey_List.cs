namespace CA.TenantManagement.Features.ClientKey;

/// <summary>List all client keys for a tenant.</summary>
public static class ClientKey_List
{
    /// <summary>Maps GET /api/v1/TENANT/Tenant/{id:int}/ClientKey.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/TENANT/Tenant/{id:int}/ClientKey", BS_ClientKey.List)
            .RequireAuthorization()
            .WithTags("ClientKey");
}

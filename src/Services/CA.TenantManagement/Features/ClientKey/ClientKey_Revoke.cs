namespace CA.TenantManagement.Features.ClientKey;

/// <summary>Revoke a client key for a tenant.</summary>
public static class ClientKey_Revoke
{
    /// <summary>Maps POST /api/v1/TENANT/Tenant/{id:int}/ClientKey/{keyId:int}/Revoke.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/TENANT/Tenant/{id:int}/ClientKey/{keyId:int}/Revoke", BS_ClientKey.Revoke)
            .RequireAuthorization()
            .WithTags("ClientKey");
}

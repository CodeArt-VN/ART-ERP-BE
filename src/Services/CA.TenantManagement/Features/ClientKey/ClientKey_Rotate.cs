namespace CA.TenantManagement.Features.ClientKey;

/// <summary>Rotate a client key (generate new secret, revoke old).</summary>
public static class ClientKey_Rotate
{
    /// <summary>Maps POST /api/v1/TENANT/Tenant/{id:int}/ClientKey/{keyId:int}/Rotate.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/TENANT/Tenant/{id:int}/ClientKey/{keyId:int}/Rotate", BS_ClientKey.Rotate)
            .RequireAuthorization()
            .WithTags("ClientKey");
}

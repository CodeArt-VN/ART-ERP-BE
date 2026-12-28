namespace CA.TenantManagement.Features.ClientKey;

/// <summary>Issue a new client key for a tenant.</summary>
public static class ClientKey_Issue
{
    /// <summary>Maps POST /api/v1/TENANT/Tenant/{id:int}/ClientKey.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/TENANT/Tenant/{id:int}/ClientKey", BS_ClientKey.Issue)
            .RequireAuthorization()
            .WithTags("ClientKey");
}

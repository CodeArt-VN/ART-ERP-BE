namespace CA.TenantManagement.Features.Tenant;

/// <summary>Update an existing tenant by ID.</summary>
public static class Tenant_Update
{
    /// <summary>Maps PUT and POST /api/v1/TENANT/Tenant/{id:int}.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapMethods("/api/v1/TENANT/Tenant/{id:int}", [HttpMethods.Put, HttpMethods.Post], BS_Tenant.Update)
            .RequireAuthorization()
            .WithTags("Tenant");
}

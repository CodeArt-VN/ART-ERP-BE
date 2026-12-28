namespace CA.TenantManagement.Features.Module;

/// <summary>List all available modules in the catalog.</summary>
public static class Module_List
{
    /// <summary>Maps GET /api/v1/TENANT/Module.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/TENANT/Module", BS_Module.List)
            .RequireAuthorization()
            .WithTags("Module");
}

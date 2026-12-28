using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.Module;

/// <summary>Business rules for the module catalog.</summary>
public static partial class BS_Module
{
    /// <summary>List all available modules in the catalog.</summary>
    /// <param name="data">Tenant management data service.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult List(ManageData data)
    {
        return Results.Ok(data.ListModules());
    }
}

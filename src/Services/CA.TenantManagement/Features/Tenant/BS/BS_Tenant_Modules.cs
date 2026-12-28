using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.Tenant;

/// <summary>Business rules for tenant lifecycle management.</summary>
public static partial class BS_Tenant
{
    /// <summary>Set the complete list of modules for a tenant (replaces existing).</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="modules">Modules to apply.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="204">Tenant not found.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult Modules(int id, List<Dictionary<string, object?>> modules, ManageData data, HttpContext http)
    {
        data.SetTenantModules(id, modules, Actor(http));
        return OkOrNoContent(data.GetTenant(id));
    }
}

using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.Tenant;

/// <summary>Business rules for tenant lifecycle management.</summary>
public static partial class BS_Tenant
{
    /// <summary>Suspend a tenant (deactivate).</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="204">Tenant not found.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult Suspend(int id, ManageData data, HttpContext http)
    {
        data.SuspendTenant(id, Actor(http));
        return OkOrNoContent(data.GetTenant(id));
    }
}

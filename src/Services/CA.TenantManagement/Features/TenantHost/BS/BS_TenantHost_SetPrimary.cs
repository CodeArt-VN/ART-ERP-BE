using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.TenantHost;

/// <summary>Business rules for tenant hosts.</summary>
public static partial class BS_TenantHost
{
    /// <summary>Set a host as the primary host for a tenant.</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="hostId">Host id.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="400">Domain not found or not verified.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult SetPrimary(int id, int hostId, ManageData data, HttpContext http)
    {
        return HostResult(() => data.SetPrimaryHost(id, hostId, Actor(http)));
    }
}

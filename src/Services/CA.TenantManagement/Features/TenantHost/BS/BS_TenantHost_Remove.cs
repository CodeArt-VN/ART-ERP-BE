using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.TenantHost;

/// <summary>Business rules for tenant hosts.</summary>
public static partial class BS_TenantHost
{
    /// <summary>Remove a host from a tenant.</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="hostId">Host id.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="400">Domain cannot be removed.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult Remove(int id, int hostId, ManageData data, HttpContext http)
    {
        return HostResult(() => data.RemoveHost(id, hostId, Actor(http)));
    }
}

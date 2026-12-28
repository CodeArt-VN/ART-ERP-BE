using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.TenantHost;

/// <summary>Business rules for tenant hosts.</summary>
public static partial class BS_TenantHost
{
    /// <summary>Add a new host to a tenant.</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="body">Request fields.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="400">Invalid domain or domain already used.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult Add(int id, Dictionary<string, object?> body, ManageData data, HttpContext http)
    {
        return HostResult(() => data.AddHost(id, body, Actor(http)));
    }
}

using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.ClientKey;

/// <summary>Business rules for tenant client keys.</summary>
public static partial class BS_ClientKey
{
    /// <summary>List all client keys for a tenant.</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult List(int id, ManageData data)
    {
        return Results.Ok(data.ListClientKeys(id));
    }
}

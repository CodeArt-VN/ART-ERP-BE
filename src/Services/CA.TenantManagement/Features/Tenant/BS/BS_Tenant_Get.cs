using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.Tenant;

/// <summary>Business rules for tenant lifecycle management.</summary>
public static partial class BS_Tenant
{
    /// <summary>Get a single tenant by ID.</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="404">Tenant not found.</response>
    /// <response code="500">Server error.</response>
    public static IResult Get(int id, ManageData data)
    {
        var item = data.GetTenant(id);
        return item == null ? Results.Problem(statusCode: StatusCodes.Status404NotFound) : Results.Ok(item);
    }
}

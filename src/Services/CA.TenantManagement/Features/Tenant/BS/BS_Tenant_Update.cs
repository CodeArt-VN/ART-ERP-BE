using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.Tenant;

/// <summary>Business rules for tenant lifecycle management.</summary>
public static partial class BS_Tenant
{
    /// <summary>Update an existing tenant by ID.</summary>
    /// <param name="id">Tenant id.</param>
    /// <param name="body">Request fields.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult Update(int id, Dictionary<string, object?> body, ManageData data, HttpContext http)
    {
        body["Id"] = id;
        return Results.Ok(data.SaveTenant(body, Actor(http)));
    }
}

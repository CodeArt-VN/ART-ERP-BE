using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.Tenant;

/// <summary>Business rules for tenant lifecycle management.</summary>
public static partial class BS_Tenant
{
    /// <summary>List tenants with optional keyword, status and plan filters.</summary>
    /// <param name="Keyword">Keyword matched against code and name.</param>
    /// <param name="Status">Tenant status filter.</param>
    /// <param name="Plan">Subscription plan code filter.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult List(string? Keyword, string? Status, string? Plan, ManageData data)
    {
        return Results.Ok(data.ListTenants(Keyword, Status, Plan));
    }
}

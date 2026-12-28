using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.SubscriptionPlan;

/// <summary>Business rules for subscription plans.</summary>
public static partial class BS_SubscriptionPlan
{
    /// <summary>Get a single subscription plan by ID.</summary>
    /// <param name="id">Subscription plan id.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="404">Subscription plan not found.</response>
    /// <response code="500">Server error.</response>
    public static IResult Get(int id, ManageData data)
    {
        var item = data.GetPlan(id);
        return item == null ? Results.Problem(statusCode: StatusCodes.Status404NotFound) : Results.Ok(item);
    }
}

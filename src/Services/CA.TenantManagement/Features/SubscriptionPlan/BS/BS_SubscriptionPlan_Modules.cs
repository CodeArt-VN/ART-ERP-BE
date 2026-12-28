using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.SubscriptionPlan;

/// <summary>Business rules for subscription plans.</summary>
public static partial class BS_SubscriptionPlan
{
    /// <summary>Set the complete list of modules for a plan (replaces existing).</summary>
    /// <param name="id">Subscription plan id.</param>
    /// <param name="moduleIds">Module ids included in the plan.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="204">Subscription plan not found.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult Modules(int id, List<int> moduleIds, ManageData data)
    {
        data.SavePlanModules(id, moduleIds);
        return OkOrNoContent(data.GetPlan(id));
    }
}

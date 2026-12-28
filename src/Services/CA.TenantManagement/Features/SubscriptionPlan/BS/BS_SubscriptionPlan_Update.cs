using CA.TenantManagement.Data;

namespace CA.TenantManagement.Features.SubscriptionPlan;

/// <summary>Business rules for subscription plans.</summary>
public static partial class BS_SubscriptionPlan
{
    /// <summary>Update an existing subscription plan by ID.</summary>
    /// <param name="id">Subscription plan id.</param>
    /// <param name="body">Request fields.</param>
    /// <param name="data">Tenant management data service.</param>
    /// <returns>HTTP result.</returns>
    /// <response code="200">Success.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="500">Server error.</response>
    public static IResult Update(int id, Dictionary<string, object?> body, ManageData data)
    {
        body["Id"] = id;
        return Results.Ok(data.SavePlan(body));
    }
}

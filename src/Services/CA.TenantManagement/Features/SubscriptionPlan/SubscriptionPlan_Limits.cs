namespace CA.TenantManagement.Features.SubscriptionPlan;

/// <summary>Set the complete list of limits for a plan (replaces existing).</summary>
public static class SubscriptionPlan_Limits
{
    /// <summary>Maps PUT /api/v1/TENANT/SubscriptionPlan/{id:int}/Limits.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPut("/api/v1/TENANT/SubscriptionPlan/{id:int}/Limits", BS_SubscriptionPlan.Limits)
            .RequireAuthorization()
            .WithTags("SubscriptionPlan");
}

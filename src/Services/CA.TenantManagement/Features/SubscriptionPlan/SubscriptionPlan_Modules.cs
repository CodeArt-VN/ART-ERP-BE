namespace CA.TenantManagement.Features.SubscriptionPlan;

/// <summary>Set the complete list of modules for a plan (replaces existing).</summary>
public static class SubscriptionPlan_Modules
{
    /// <summary>Maps PUT /api/v1/TENANT/SubscriptionPlan/{id:int}/Modules.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPut("/api/v1/TENANT/SubscriptionPlan/{id:int}/Modules", BS_SubscriptionPlan.Modules)
            .RequireAuthorization()
            .WithTags("SubscriptionPlan");
}

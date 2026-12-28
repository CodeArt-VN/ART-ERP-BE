namespace CA.TenantManagement.Features.SubscriptionPlan;

/// <summary>List all subscription plans.</summary>
public static class SubscriptionPlan_List
{
    /// <summary>Maps GET /api/v1/TENANT/SubscriptionPlan.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/TENANT/SubscriptionPlan", BS_SubscriptionPlan.List)
            .RequireAuthorization()
            .WithTags("SubscriptionPlan");
}

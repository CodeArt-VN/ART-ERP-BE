namespace CA.TenantManagement.Features.SubscriptionPlan;

/// <summary>Create a new subscription plan.</summary>
public static class SubscriptionPlan_Create
{
    /// <summary>Maps POST /api/v1/TENANT/SubscriptionPlan.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/TENANT/SubscriptionPlan", BS_SubscriptionPlan.Create)
            .RequireAuthorization()
            .WithTags("SubscriptionPlan");
}

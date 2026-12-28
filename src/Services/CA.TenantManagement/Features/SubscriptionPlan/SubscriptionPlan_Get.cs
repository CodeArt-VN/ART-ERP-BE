namespace CA.TenantManagement.Features.SubscriptionPlan;

/// <summary>Get a single subscription plan by ID.</summary>
public static class SubscriptionPlan_Get
{
    /// <summary>Maps GET /api/v1/TENANT/SubscriptionPlan/{id:int}.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapGet("/api/v1/TENANT/SubscriptionPlan/{id:int}", BS_SubscriptionPlan.Get)
            .RequireAuthorization()
            .WithTags("SubscriptionPlan");
}

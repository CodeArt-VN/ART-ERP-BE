namespace CA.TenantManagement.Features.SubscriptionPlan;

/// <summary>Update an existing subscription plan by ID.</summary>
public static class SubscriptionPlan_Update
{
    /// <summary>Maps PUT and POST /api/v1/TENANT/SubscriptionPlan/{id:int}.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapMethods("/api/v1/TENANT/SubscriptionPlan/{id:int}", [HttpMethods.Put, HttpMethods.Post], BS_SubscriptionPlan.Update)
            .RequireAuthorization()
            .WithTags("SubscriptionPlan");
}

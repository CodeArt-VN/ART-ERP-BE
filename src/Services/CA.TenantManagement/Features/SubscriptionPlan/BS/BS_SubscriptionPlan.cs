namespace CA.TenantManagement.Features.SubscriptionPlan;

/// <summary>Business rules for subscription plans.</summary>
public static partial class BS_SubscriptionPlan
{
    /// <summary>Returns 200 with the value, or 204 when the value is null.</summary>
    /// <param name="value">Response value.</param>
    /// <returns>HTTP result.</returns>
    private static IResult OkOrNoContent(object? value) => value == null ? Results.NoContent() : Results.Ok(value);
}

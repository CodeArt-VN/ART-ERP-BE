namespace CA.TenantManagement.Features.Tenant;

/// <summary>Business rules for tenant lifecycle management.</summary>
public static partial class BS_Tenant
{
    /// <summary>Returns the acting client key id.</summary>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>Client key id or "tenant-manage".</returns>
    private static string Actor(HttpContext http) => http.User.FindFirst("client_key_id")?.Value ?? "tenant-manage";

    /// <summary>Returns 200 with the value, or 204 when the value is null.</summary>
    /// <param name="value">Response value.</param>
    /// <returns>HTTP result.</returns>
    private static IResult OkOrNoContent(object? value) => value == null ? Results.NoContent() : Results.Ok(value);
}

namespace CA.TenantManagement.Features.ClientKey;

/// <summary>Business rules for tenant client keys.</summary>
public static partial class BS_ClientKey
{
    /// <summary>Returns the acting client key id.</summary>
    /// <param name="http">Current HTTP context.</param>
    /// <returns>Client key id or "tenant-manage".</returns>
    private static string Actor(HttpContext http) => http.User.FindFirst("client_key_id")?.Value ?? "tenant-manage";
}

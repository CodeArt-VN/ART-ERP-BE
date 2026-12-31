using System.Security.Claims;

namespace CA.OSM.Execution.Infrastructure.Helpers;

/// <summary>Extracts tenant id from claims or headers.</summary>
public static class TenantIdAccessor
{
    /// <summary>Returns the tenant id from the principal, or null when unknown.</summary>
    /// <param name="user">Principal.</param>
    /// <returns>Tenant id or null.</returns>
    public static string? From(ClaimsPrincipal user)
    {
        var id = user.FindFirst("tenant_id")?.Value ?? user.FindFirst("tenant")?.Value;
        return string.IsNullOrWhiteSpace(id) || id.Length > 100 ? null : id;
    }
}

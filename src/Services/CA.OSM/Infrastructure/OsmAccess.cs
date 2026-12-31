using System.Security.Claims;
using CA.Auth;
using CA.DAL;
using Microsoft.Extensions.Options;

namespace CA.OSM.Infrastructure;

/// <summary>Access rules for campaign and configuration management.</summary>
public static class OsmAccess
{
    /// <summary>Authorization policy for campaign management.</summary>
    public const string AdminPolicy = "OsmAdmin";

    /// <summary>Authorization policy for campaign control (Pause/Resume/Stop).</summary>
    public const string ControlPolicy = "OsmCampaignControl";

    /// <summary>Whether <paramref name="user"/> may manage campaigns and configuration.</summary>
    /// <param name="user">Principal.</param>
    /// <param name="options">Service options.</param>
    /// <returns>True when allowed.</returns>
    public static bool IsAdmin(ClaimsPrincipal user, OsmOptions options)
    {
        if (user.Identity?.IsAuthenticated != true) return false;
        if (options.AllowAnyAuthenticatedAdmin) return true;

        var roles = user.Claims
            .Where(c => c.Type is "role" or ClaimsNames.Roles or ClaimTypes.Role)
            .Select(c => c.Value);
        if (roles.Any(r => options.AdminRoles.Contains(r, StringComparer.OrdinalIgnoreCase))) return true;

        return !string.IsNullOrWhiteSpace(options.AdminScope)
            && user.GetScopes().Contains(options.AdminScope, StringComparer.Ordinal);
    }

    /// <summary>Whether <paramref name="user"/> may control campaigns (Pause/Resume/Stop).</summary>
    /// <param name="user">Principal.</param>
    /// <param name="options">Service options.</param>
    /// <returns>True when allowed.</returns>
    public static bool IsControlAllowed(ClaimsPrincipal user, OsmOptions options)
    {
        if (user.Identity?.IsAuthenticated != true) return false;
        if (options.AllowAnyAuthenticatedAdmin) return true;

        var roles = user.Claims
            .Where(c => c.Type is "role" or ClaimsNames.Roles or ClaimTypes.Role)
            .Select(c => c.Value);
        if (roles.Any(r => options.AdminRoles.Contains(r, StringComparer.OrdinalIgnoreCase))) return true;

        return !string.IsNullOrWhiteSpace(options.ControlScope)
            && user.GetScopes().Contains(options.ControlScope, StringComparer.Ordinal);
    }

    /// <summary>Rejects a CRUD write from a caller without admin access.</summary>
    /// <param name="context">CRUD context.</param>
    public static void RequireAdmin(CrudContext context)
    {
        var options = context.Http.RequestServices.GetRequiredService<IOptions<OsmOptions>>().Value;
        if (!IsAdmin(context.Http.User, options))
        {
            throw new CrudException("Notification administration rights are required.", StatusCodes.Status403Forbidden);
        }
    }

    /// <summary>Rejects a control request from a caller without control access.</summary>
    /// <param name="context">CRUD context.</param>
    public static void RequireControl(CrudContext context)
    {
        var options = context.Http.RequestServices.GetRequiredService<IOptions<OsmOptions>>().Value;
        if (!IsControlAllowed(context.Http.User, options))
        {
            throw new CrudException("Campaign control rights are required.", StatusCodes.Status403Forbidden);
        }
    }
}

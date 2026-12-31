using System.Security.Claims;
using CA.Auth;
using CA.DAL;
using Microsoft.Extensions.Options;

namespace CA.OSM.Execution.Infrastructure;

/// <summary>Access rules for campaign execution management.</summary>
public static class OsmExecAccess
{
    /// <summary>Authorization policy for campaign management.</summary>
    public const string AdminPolicy = "OsmExecAdmin";

    /// <summary>Whether <paramref name="user"/> may manage campaigns.</summary>
    /// <param name="user">Principal.</param>
    /// <param name="options">Service options.</param>
    /// <returns>True when allowed.</returns>
    public static bool IsAdmin(ClaimsPrincipal user, OsmExecOptions options)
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

    /// <summary>Rejects a CRUD write from a caller without admin access.</summary>
    /// <param name="context">CRUD context.</param>
    public static void RequireAdmin(CrudContext context)
    {
        var options = context.Http.RequestServices.GetRequiredService<IOptions<OsmExecOptions>>().Value;
        if (!OsmExecAccess.IsAdmin(context.Http.User, options))
        {
            throw new CrudException("Campaign administration rights are required.", StatusCodes.Status403Forbidden);
        }
    }
}

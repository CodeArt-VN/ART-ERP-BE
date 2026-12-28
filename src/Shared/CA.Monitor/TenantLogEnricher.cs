using Microsoft.AspNetCore.Http;
using Serilog.Core;
using Serilog.Events;

namespace CA.Monitor;

/// <summary>Adds TenantId from the current request when present.</summary>
public sealed class TenantLogEnricher : ILogEventEnricher
{
    /// <summary>Key in <see cref="HttpContext.Items"/> holding the tenant resolved for the request.</summary>
    public const string ItemKey = "TenantId";

    /// <summary>Maximum length of a logged tenant identifier.</summary>
    private const int MaxLength = 128;

    private readonly IHttpContextAccessor _accessor;

    /// <summary>Creates the enricher.</summary>
    /// <param name="accessor">Accessor of the current HTTP context.</param>
    public TenantLogEnricher(IHttpContextAccessor accessor)
    {
        _accessor = accessor;
    }

    /// <summary>Adds the TenantId property to the log event.</summary>
    /// <param name="logEvent">Log event to enrich.</param>
    /// <param name="propertyFactory">Factory used to create the property.</param>
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var context = _accessor.HttpContext;
        if (context is null)
        {
            return;
        }

        var tenantId = Resolve(context);
        if (tenantId is null)
        {
            return;
        }

        if (tenantId.Length > MaxLength)
        {
            tenantId = tenantId[..MaxLength];
        }

        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("TenantId", tenantId));
    }

    /// <summary>Resolves the tenant from the authenticated claim, the request items, then the headers.</summary>
    /// <param name="context">Current HTTP context.</param>
    /// <returns>Tenant identifier, or null when absent.</returns>
    private static string? Resolve(HttpContext context)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            var claim = user.FindFirst("tenant_id")?.Value
                ?? user.FindFirst("TenantId")?.Value
                ?? user.FindFirst("tid")?.Value;
            if (!string.IsNullOrWhiteSpace(claim))
            {
                return claim.Trim();
            }
        }

        if (context.Items.TryGetValue(ItemKey, out var item)
            && item is string resolved
            && !string.IsNullOrWhiteSpace(resolved))
        {
            return resolved.Trim();
        }

        var headers = context.Request.Headers;
        var tenantId = headers["X-Tenant-Id"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            tenantId = headers["TenantId"].FirstOrDefault();
        }

        return string.IsNullOrWhiteSpace(tenantId) ? null : tenantId.Trim();
    }
}

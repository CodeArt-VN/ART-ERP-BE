using Microsoft.AspNetCore.Http;
using Serilog.Core;
using Serilog.Events;

namespace CA.Monitor;

/// <summary>Adds TenantId from the current request headers when present.</summary>
public sealed class TenantLogEnricher : ILogEventEnricher
{
    private readonly IHttpContextAccessor _accessor;

    public TenantLogEnricher(IHttpContextAccessor accessor)
    {
        _accessor = accessor;
    }

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var headers = _accessor.HttpContext?.Request.Headers;
        var tenantId = headers?["X-Tenant-Id"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            tenantId = headers?["TenantId"].FirstOrDefault();
        }

        if (string.IsNullOrWhiteSpace(tenantId))
        {
            return;
        }

        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("TenantId", tenantId.Trim()));
    }
}

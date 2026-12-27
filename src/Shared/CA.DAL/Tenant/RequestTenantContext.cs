using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace CA.DAL;

/// <summary>
/// Resolves <see cref="ITenantContext.TenantId"/> from <c>X-Tenant-Id</c>,
/// then legacy <c>TenantId</c>, then <c>Tenant:DefaultId</c> for local hosts.
/// </summary>
public sealed class RequestTenantContext : ITenantContext
{
    public const string HeaderName = "X-Tenant-Id";
    public const string LegacyHeaderName = "TenantId";

    public RequestTenantContext(IHttpContextAccessor accessor, IConfiguration configuration)
    {
        var headers = accessor.HttpContext?.Request.Headers;
        var header = headers?[HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(header))
        {
            header = headers?[LegacyHeaderName].FirstOrDefault();
        }

        if (!string.IsNullOrWhiteSpace(header))
        {
            TenantId = header.Trim();
            return;
        }

        var fallback = configuration["Tenant:DefaultId"];
        if (!string.IsNullOrWhiteSpace(fallback))
        {
            TenantId = fallback.Trim();
            return;
        }

        throw new InvalidOperationException("TenantId is required.");
    }

    public string TenantId { get; }
}

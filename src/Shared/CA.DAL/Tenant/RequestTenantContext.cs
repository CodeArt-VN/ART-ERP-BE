using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace CA.DAL;

/// <summary>
/// Resolves <see cref="ITenantContext.TenantId"/> from <c>X-Tenant-Id</c> or <c>TenantId</c> header.
/// No default tenant - missing or invalid tenant header throws error.
/// </summary>
public sealed class RequestTenantContext : ITenantContext
{
    /// <summary>Standard tenant header.</summary>
    public const string HeaderName = "X-Tenant-Id";

    /// <summary>Legacy tenant header.</summary>
    public const string LegacyHeaderName = "TenantId";

    /// <summary>Creates the tenant context for the current request.</summary>
    /// <param name="accessor">Current HTTP context accessor.</param>
    /// <param name="configuration">Application configuration (not used for tenant resolution).</param>
    public RequestTenantContext(IHttpContextAccessor accessor, IConfiguration configuration)
    {
        RequestAborted = accessor.HttpContext?.RequestAborted ?? CancellationToken.None;
        var headers = accessor.HttpContext?.Request.Headers;
        var header = headers?[HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(header))
        {
            header = headers?[LegacyHeaderName].FirstOrDefault();
        }

        if (string.IsNullOrWhiteSpace(header))
        {
            throw new InvalidOperationException("X-Tenant-Id header is required.");
        }

        TenantId = header.Trim();
    }

    /// <inheritdoc />
    public string TenantId { get; }

    /// <inheritdoc />
    public DbRole DbRole { get; set; } = DbRole.Primary;

    /// <summary>Token signalled when the originating HTTP request is aborted.</summary>
    internal CancellationToken RequestAborted { get; }
}

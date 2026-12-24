using Microsoft.Extensions.Configuration;

namespace ART.ERP.DAL;

/// <summary>
/// Default tenant context. Uses <c>Tenant:DefaultId</c> and <c>ConnectionStrings:Default</c>
/// until request-scoped tenant resolution is wired.
/// </summary>
public sealed class ConfigurationTenantContext : ITenantContext
{
    public ConfigurationTenantContext(IConfiguration configuration)
    {
        TenantId = configuration["Tenant:DefaultId"] ?? "default";
        ConnectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
    }

    public string TenantId { get; }

    public string ConnectionString { get; }
}

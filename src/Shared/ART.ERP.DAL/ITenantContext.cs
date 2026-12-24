namespace ART.ERP.DAL;

/// <summary>
/// Current tenant identity and the SQL Server connection string for that tenant database.
/// </summary>
public interface ITenantContext
{
    /// <summary>Stable tenant key for the current request or job.</summary>
    string TenantId { get; }

    /// <summary>Connection string of the tenant database.</summary>
    string ConnectionString { get; }
}

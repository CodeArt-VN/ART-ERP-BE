namespace CA.DAL;

/// <summary>
/// Current tenant identity for the request or job. Connection strings stay inside the resolver.
/// </summary>
public interface ITenantContext
{
    /// <summary>Stable tenant key for the current request or job.</summary>
    string TenantId { get; }
}

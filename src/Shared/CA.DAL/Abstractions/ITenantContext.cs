namespace CA.DAL;

/// <summary>
/// Current tenant identity for the request or job. Connection strings stay inside the resolver.
/// </summary>
public interface ITenantContext
{
    /// <summary>Stable tenant key for the current request or job.</summary>
    string TenantId { get; }

    /// <summary>
    /// Default role for reads in this scope. Writes and transactions always use <see cref="DbRole.Primary"/>.
    /// </summary>
    DbRole DbRole { get; set; }
}

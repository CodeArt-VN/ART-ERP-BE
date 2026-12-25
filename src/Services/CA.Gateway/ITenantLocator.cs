namespace CA.Gateway;

public interface ITenantLocator
{
    /// <summary>
    /// Resolve tenant ID by the request hostname. Returns null when the host does not belong to any tenant.
    /// </summary>
    Task<int?> ResolveAsync(string host);
}

namespace CA.Gateway;

/// <summary>
/// Matches method + path against the new-BE route list. Everything else goes to the old BE.
/// Supports domain-based routing override.
/// </summary>
public sealed class RouteTable
{
    private readonly HashSet<string> _exact;
    private readonly List<(string Method, string Prefix)> _prefixes;
    private readonly Dictionary<string, bool> _domainRoutes;

    public RouteTable(IEnumerable<string> routes, Dictionary<string, bool>? domainRoutes = null)
    {
        _exact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _prefixes = [];
        _domainRoutes = domainRoutes ?? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in routes)
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.Trim() == "*")
            {
                continue;
            }

            var parts = raw.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2)
            {
                throw new InvalidOperationException($"Invalid gateway route '{raw}'. Use 'METHOD /path'.");
            }

            var method = parts[0].ToUpperInvariant();
            var path = NormalizePath(parts[1]);
            if (path.EndsWith("/*", StringComparison.Ordinal))
            {
                _prefixes.Add((method, path[..^1]));
            }
            else
            {
                _exact.Add(method + " " + path);
            }
        }
    }

    public bool IsNewBe(string method, PathString path, string? host = null)
    {
        // Domain-based routing override
        if (!string.IsNullOrEmpty(host) && _domainRoutes.TryGetValue(host, out var forceNew))
        {
            if (forceNew)
            {
                return true;
            }
            return false;
        }

        var normalized = NormalizePath(path.Value ?? "/");
        var key = method.ToUpperInvariant() + " " + normalized;
        if (_exact.Contains(key))
        {
            return true;
        }

        foreach (var prefix in _prefixes)
        {
            if (string.Equals(prefix.Method, method, StringComparison.OrdinalIgnoreCase)
                && normalized.StartsWith(prefix.Prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "/";
        }

        var value = path.StartsWith('/') ? path : "/" + path;
        return value.Length > 1 ? value.TrimEnd('/') : value;
    }
}

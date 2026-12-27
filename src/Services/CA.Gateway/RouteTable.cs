using System.Text.Json;

namespace CA.Gateway;

/// <summary>
/// Matches method + path against routes loaded from the per-service OpenAPI documents.
/// A hit selects the owning new-BE service; everything else goes to the old BE.
/// </summary>
public sealed class RouteTable
{
    private static readonly HashSet<string> HttpMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"
    };

    private static readonly JsonDocumentOptions ParseOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly List<RouteEntry> _routes;

    private RouteTable(List<RouteEntry> routes)
    {
        _routes = routes;
    }

    /// <summary>
    /// Gets the number of routes held in memory.
    /// </summary>
    public int Count => _routes.Count;

    /// <summary>
    /// Gets the distinct service names referenced by the loaded routes.
    /// </summary>
    public IEnumerable<string> Services => _routes.Select(route => route.Service).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Loads routes from each OpenAPI JSON file into memory.
    /// </summary>
    /// <param name="openApiFiles">Paths of the per-service OpenAPI JSON files.</param>
    /// <returns>A route table containing the routes from all files.</returns>
    public static RouteTable Load(IReadOnlyList<string> openApiFiles)
    {
        if (openApiFiles.Count == 0)
            throw new InvalidOperationException("OpenAPI catalog is empty.");

        var routes = new List<RouteEntry>();
        foreach (var file in openApiFiles)
        {
            using var stream = File.OpenRead(file);
            using var doc = JsonDocument.Parse(stream, ParseOptions);

            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("paths", out var paths)
                || paths.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException($"OpenAPI document has no paths: {file}");

            routes.AddRange(ParseRoutes(doc.RootElement));
        }

        if (routes.Count == 0)
            throw new InvalidOperationException("OpenAPI catalog has no routable paths.");

        return new RouteTable(routes);
    }

    /// <summary>
    /// Finds the most specific route for the given HTTP method and path.
    /// </summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The request path.</param>
    /// <returns>The matching route, or null when no route matches.</returns>
    public RouteMatch? Match(string method, PathString path)
    {
        var normalized = NormalizePath(path.Value ?? "/");
        var segments = Split(normalized);
        var verb = method.ToUpperInvariant();

        RouteEntry? best = null;
        foreach (var route in _routes)
        {
            if (!string.Equals(route.Method, verb, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!SegmentsMatch(route.Segments, segments))
                continue;

            if (best is null || route.Specificity > best.Specificity)
                best = route;
        }

        return best is null ? null : new RouteMatch(best.Service, best.Template);
    }

    private static List<RouteEntry> ParseRoutes(JsonElement root)
    {
        var routes = new List<RouteEntry>();

        if (!root.TryGetProperty("paths", out var paths) || paths.ValueKind != JsonValueKind.Object)
            return routes;

        foreach (var pathProp in paths.EnumerateObject())
        {
            var template = NormalizePath(pathProp.Name);
            if (IsGatewayOwnedHealth(template))
                continue;

            if (pathProp.Value.ValueKind != JsonValueKind.Object)
                continue;

            var pathService = ReadService(pathProp.Value);
            foreach (var op in pathProp.Value.EnumerateObject())
            {
                if (!HttpMethods.Contains(op.Name))
                    continue;

                var service = ReadService(op.Value) ?? pathService;
                if (string.IsNullOrWhiteSpace(service))
                    continue; // skip entries without x-art-service

                routes.Add(new RouteEntry(op.Name.ToUpperInvariant(), template, Split(template), service));
            }
        }

        return routes;
    }

    private static bool SegmentsMatch(string[] template, string[] actual)
    {
        if (template.Length != actual.Length)
            return false;

        for (var i = 0; i < template.Length; i++)
        {
            if (IsParameter(template[i]))
            {
                if (actual[i].Length == 0)
                    return false;
                continue;
            }

            if (!string.Equals(template[i], actual[i], StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static bool IsParameter(string segment)
        => segment.Length >= 2 && segment[0] == '{' && segment[^1] == '}';

    private static string[] Split(string path)
        => path.Split('/', StringSplitOptions.RemoveEmptyEntries);

    private static string? ReadService(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty("x-art-service", out var value)
            && value.ValueKind == JsonValueKind.String)
        {
            var service = value.GetString();
            return string.IsNullOrWhiteSpace(service) ? null : service.Trim();
        }

        return null;
    }

    private static bool IsGatewayOwnedHealth(string path)
        => path.Equals("/health", StringComparison.OrdinalIgnoreCase)
           || path.StartsWith("/health/", StringComparison.OrdinalIgnoreCase);

    private static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "/";

        var value = path.StartsWith('/') ? path : "/" + path;
        return value.Length > 1 ? value.TrimEnd('/') : value;
    }

    private sealed class RouteEntry
    {
        public RouteEntry(string method, string template, string[] segments, string service)
        {
            Method = method;
            Template = template;
            Segments = segments;
            Service = service;
            Specificity = segments.Count(segment => !IsParameter(segment));
        }

        public string Method { get; }
        public string Template { get; }
        public string[] Segments { get; }
        public string Service { get; }
        public int Specificity { get; }
    }
}

/// <summary>
/// Describes the service that owns a matched route.
/// </summary>
/// <param name="Service">The owning service name.</param>
/// <param name="Template">The matched OpenAPI path template.</param>
public sealed record RouteMatch(string Service, string Template);

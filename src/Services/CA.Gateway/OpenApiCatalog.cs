using System.Buffers;
using System.Text.Json;

namespace CA.Gateway;

internal static class OpenApiCatalog
{
    private static readonly JsonDocumentOptions ParseOpts = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>
    /// Resolve a single merged OpenAPI JSON string from all *.json files in artifacts/openapi/.
    /// Falls back to the legacy single-file path when no directory is found.
    /// </summary>
    public static string Resolve(IConfiguration configuration, IHostEnvironment environment)
    {
        // 1) Try directory-based multi-file loading first
        var dir = FindOpenApiDirectory(environment);
        if (dir is not null)
        {
            return MergeAllJsonFiles(dir);
        }

        // 2) Fallback: legacy single-file resolution
        var legacy = ResolveLegacy(configuration, environment);
        return File.Exists(legacy) ? File.ReadAllText(legacy) : throw new InvalidOperationException($"OpenAPI catalog not found. Set Gateway:OpenApiPath or place JSON files in artifacts/openapi/.");
    }

    private static string? FindOpenApiDirectory(IHostEnvironment environment)
    {
        foreach (var start in new[] { environment.ContentRootPath, AppContext.BaseDirectory })
        {
            if (string.IsNullOrWhiteSpace(start)) continue;

            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, "artifacts", "openapi");
                if (Directory.Exists(candidate) && Directory.GetFiles(candidate, "*.json").Length > 0)
                {
                    return Path.GetFullPath(candidate);
                }

                dir = dir.Parent;
            }
        }

        return null;
    }

    private static string MergeAllJsonFiles(string directory)
    {
        var files = Directory.GetFiles(directory, "*.json").OrderBy(f => f).ToArray();
        if (files.Length == 0) return "{}";

        // Parse all files into JsonElement trees
        var pathItems = new Dictionary<string, (string method, string path, string rawValue)>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            var doc = JsonDocument.Parse(File.ReadAllBytes(file), ParseOpts);

            // Collect top-level props from first file (except "paths")
            if (file == files[0])
            {
                // We'll write them below
            }

            if (!doc.RootElement.TryGetProperty("paths", out var paths) || paths.ValueKind != JsonValueKind.Object)
                continue;

            foreach (var pathItem in paths.EnumerateObject())
            {
                if (pathItem.Value.ValueKind != JsonValueKind.Object) continue;

                foreach (var op in pathItem.Value.EnumerateObject())
                {
                    var key = $"{op.Name}:{pathItem.Name}"; // method:path
                    pathItems[key] = (op.Name, pathItem.Name, op.Value.GetRawText());
                }
            }

            doc.Dispose();
        }

        // Build merged document using ArrayBufferWriter + Utf8JsonWriter
        var writer = new ArrayBufferWriter<byte>();
        using (var utf8Writer = new Utf8JsonWriter(writer))
        {
            var firstDoc = JsonDocument.Parse(File.ReadAllBytes(files[0]), ParseOpts);

            utf8Writer.WriteStartObject();

            // Write top-level props from first file (openapi, info, etc.)
            foreach (var prop in firstDoc.RootElement.EnumerateObject())
            {
                if (prop.NameEquals("paths")) continue;
                utf8Writer.WritePropertyName(prop.Name);
                utf8Writer.WriteRawValue(prop.Value.GetRawText(), skipInputValidation: false);
            }

            // Write merged paths sorted by path then method
            var sorted = pathItems.Values.OrderBy(x => x.path, StringComparer.OrdinalIgnoreCase)
                                           .ThenBy(x => x.method).ToArray();

            utf8Writer.WritePropertyName("paths");
            utf8Writer.WriteStartObject();

            foreach (var (method, path, rawValue) in sorted)
            {
                utf8Writer.WritePropertyName(method);
                utf8Writer.WriteRawValue(rawValue, skipInputValidation: false);
            }

            utf8Writer.WriteEndObject(); // paths
            utf8Writer.WriteEndObject(); // root

            firstDoc.Dispose();
        }

        return System.Text.Encoding.UTF8.GetString(writer.WrittenSpan);
    }

    /// <summary>
    /// Legacy single-file resolution (kept for backward compatibility).
    /// </summary>
    private static string ResolveLegacy(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration["Gateway:OpenApiPath"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var full = Path.IsPathRooted(configured)
                ? configured
                : Path.GetFullPath(Path.Combine(environment.ContentRootPath, configured));

            if (!File.Exists(full))
                throw new InvalidOperationException($"Gateway:OpenApiPath not found: {full}");

            return full;
        }

        foreach (var start in new[] { environment.ContentRootPath, AppContext.BaseDirectory })
        {
            if (string.IsNullOrWhiteSpace(start)) continue;

            var beside = Path.Combine(start, "openapi.json");
            if (File.Exists(beside))
                return Path.GetFullPath(beside);

            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, "artifacts", "openapi", "openapi.json");
                if (File.Exists(candidate))
                    return candidate;

                dir = dir.Parent;
            }
        }

        throw new InvalidOperationException("OpenAPI catalog not found. Generate artifacts/openapi/openapi.json or set Gateway:OpenApiPath.");
    }
}

namespace CA.Gateway;

/// <summary>
/// Locates the per-service OpenAPI documents in artifacts/openapi/.
/// </summary>
internal static class OpenApiCatalog
{
    /// <summary>
    /// Returns every *.json file in the nearest artifacts/openapi/ directory,
    /// ordered by file name so route precedence is deterministic.
    /// </summary>
    /// <param name="environment">The host environment used to start the search.</param>
    /// <returns>Absolute paths of the OpenAPI JSON files.</returns>
    public static IReadOnlyList<string> ResolveFiles(IHostEnvironment environment)
    {
        foreach (var start in new[] { environment.ContentRootPath, AppContext.BaseDirectory })
        {
            if (string.IsNullOrWhiteSpace(start)) continue;

            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "artifacts", "openapi");
                if (!Directory.Exists(candidate)) continue;

                var files = Directory.GetFiles(candidate, "*.json")
                    .OrderBy(file => Path.GetFileName(file), StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (files.Length > 0)
                    return files;
            }
        }

        throw new InvalidOperationException("OpenAPI catalog not found. Build the services to generate artifacts/openapi/*.json.");
    }
}

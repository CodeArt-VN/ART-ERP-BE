using System.Text.Json;

namespace CA.Monitor;

/// <summary>
/// Injects the `x-art-service` extension into every OpenAPI operation so Gateway can route requests.
/// The service name is read from the `ART_SERVICE_NAME` environment variable or falls back to assembly name.
/// </summary>
public sealed class OpenApiServiceTransformer : Microsoft.AspNetCore.OpenApi.IOpenApiDocumentTransformer
{
    private readonly string _serviceName;

    public OpenApiServiceTransformer(string? serviceName = null)
    {
        _serviceName = serviceName ?? Environment.GetEnvironmentVariable("ART_SERVICE_NAME")
            ?? typeof(OpenApiServiceTransformer).Assembly.GetName().Name;
    }

    public Task TransformAsync(Microsoft.OpenApi.OpenApiDocument document, Microsoft.AspNetCore.OpenApi.OpenApiDocumentTransformerContext context, CancellationToken ct)
    {
        foreach (var path in document.Paths)
        {
            // Skip health endpoints — Gateway owns /health, no routing needed
            if (path.Key.Equals("/health", StringComparison.OrdinalIgnoreCase)
                || path.Key.StartsWith("/health/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var serviceExt = new Microsoft.OpenApi.Extensions.OpenApiExtensionTypeSerializer();
            
            foreach (var operation in path.Value.Operations)
            {
                // Inject x-art-service into each operation
                if (operation.Value.Extensions is not null)
                {
                    operation.Value.Extensions["x-art-service"] = new Microsoft.OpenApi.Any.OpenApiString(_serviceName);
                }
                else
                {
                    operation.Value.Extensions = new Dictionary<string, Microsoft.OpenApi.IOpenApiExtension>
                    {
                        ["x-art-service"] = new Microsoft.OpenApi.Any.OpenApiString(_serviceName)
                    };
                }

                // Also inject at path-item level so ReadService fallback works
                if (path.Value.Extensions is not null)
                {
                    path.Value.Extensions["x-art-service"] = new Microsoft.OpenApi.Any.OpenApiString(_serviceName);
                }
                else
                {
                    path.Value.Extensions = new Dictionary<string, Microsoft.OpenApi.IOpenApiExtension>
                    {
                        ["x-art-service"] = new Microsoft.OpenApi.Any.OpenApiString(_serviceName)
                    };
                }
            }
        }

        return Task.CompletedTask;
    }
}

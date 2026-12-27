using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;

namespace CA.Monitor;

/// <summary>
/// Injects the `x-art-service` extension into every OpenAPI operation so Gateway can route requests.
/// The service name is read from the constructor, then the `ART_SERVICE_NAME` environment variable,
/// and falls back to the host application name.
/// </summary>
public sealed class OpenApiServiceTransformer : IOpenApiDocumentTransformer
{
    private const string ExtensionName = "x-art-service";

    private readonly string? _serviceName;

    /// <summary>
    /// Creates a transformer that tags OpenAPI operations with the owning service name.
    /// </summary>
    /// <param name="serviceName">The service name to write into `x-art-service`.</param>
    public OpenApiServiceTransformer(string? serviceName = null)
    {
        _serviceName = string.IsNullOrWhiteSpace(serviceName)
            ? Environment.GetEnvironmentVariable("ART_SERVICE_NAME")
            : serviceName;
    }

    /// <summary>
    /// Adds `x-art-service` to each non-health path item and its operations.
    /// </summary>
    /// <param name="document">The OpenAPI document to transform.</param>
    /// <param name="context">The transformer context for the current document.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A completed task.</returns>
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken ct)
    {
        if (document.Paths is null)
        {
            return Task.CompletedTask;
        }

        var serviceName = string.IsNullOrWhiteSpace(_serviceName)
            ? context.ApplicationServices.GetRequiredService<IHostEnvironment>().ApplicationName
            : _serviceName;

        foreach (var (path, item) in document.Paths)
        {
            // Skip health endpoints — Gateway owns /health, no routing needed
            if (path.Equals("/health", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/health/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (item.Operations is not { Count: > 0 } operations)
            {
                continue;
            }

            // Also inject at path-item level so ReadService fallback works
            if (item is IOpenApiExtensible pathItem)
            {
                SetService(pathItem, serviceName);
            }

            foreach (var operation in operations.Values)
            {
                SetService(operation, serviceName);
            }
        }

        return Task.CompletedTask;
    }

    private static void SetService(IOpenApiExtensible element, string serviceName)
    {
        element.Extensions ??= new Dictionary<string, IOpenApiExtension>();
        element.Extensions[ExtensionName] = new JsonNodeExtension(JsonValue.Create(serviceName));
    }
}

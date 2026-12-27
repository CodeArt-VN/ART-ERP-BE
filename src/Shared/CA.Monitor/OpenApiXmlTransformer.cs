using System.Reflection;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace CA.Monitor;

public sealed class OpenApiXmlTransformer : Microsoft.AspNetCore.OpenApi.IOpenApiDocumentTransformer
{
    private readonly Dictionary<string, string> _summaries = new();

    public OpenApiXmlTransformer(string xmlPath)
    {
        if (!File.Exists(xmlPath)) return;

        var doc = XDocument.Load(xmlPath);
        var members = doc.Descendants("member")
            .Where(m => m.Attribute("name")?.Value.StartsWith("M:") == true);

        foreach (var member in members)
        {
            var name = member.Attribute("name")?.Value;
            var summary = member.Element("summary")?.Value?.Trim();
            if (name is not null && summary is not null)
                _summaries[name] = summary;
        }
    }

    public async Task TransformAsync(Microsoft.OpenApi.OpenApiDocument document, Microsoft.AspNetCore.OpenApi.OpenApiDocumentTransformerContext context, CancellationToken ct)
    {
        foreach (var path in document.Paths)
        {
            if (path.Value.Operations is not { } operations) continue;

            foreach (var operation in operations)
            {
                // Find matching ApiDescription to get handler method name
                var apiDesc = context.DescriptionGroups
                    .SelectMany(g => g.Items)
                    .FirstOrDefault(a => 
                        string.Equals(a.HttpMethod, operation.Key.Method, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(a.RelativePath?.TrimStart('/'), path.Key.TrimStart('/'), StringComparison.OrdinalIgnoreCase));

                if (apiDesc == null) continue;

                // Try ControllerActionDescriptor first
                var handlerMethod = (apiDesc.ActionDescriptor as Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor)?.MethodInfo;

                // Fallback: try to get from endpoint metadata (minimal APIs)
                if (handlerMethod == null && apiDesc.ActionDescriptor is not null)
                {
                    var descriptorType = apiDesc.ActionDescriptor.GetType();
                    var handlerProp = descriptorType.GetProperty("HandlerMethod") ?? 
                                     descriptorType.GetProperty("Handler");
                    if (handlerProp != null)
                    {
                        var handler = handlerProp.GetValue(apiDesc.ActionDescriptor);
                        if (handler is MethodInfo mi)
                            handlerMethod = mi;
                    }
                }

                if (handlerMethod is not null)
                {
                    var methodKey = $"M:{handlerMethod.DeclaringType?.FullName}.{handlerMethod.Name}({string.Join(",", handlerMethod.GetParameters().Select(p => p.ParameterType.FullName))})";
                    
                    if (_summaries.TryGetValue(methodKey, out var summary))
                    {
                        operation.Value.Summary = summary;
                    }
                }
            }
        }

        await Task.CompletedTask;
    }
}

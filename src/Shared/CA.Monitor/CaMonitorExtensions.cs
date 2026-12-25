using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Formatting.Compact;

namespace CA.Monitor;

public static class CaMonitorExtensions
{
    public static WebApplicationBuilder AddCaMonitor(
        this WebApplicationBuilder builder,
        string serviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        var resolvedName = Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME");
        if (string.IsNullOrWhiteSpace(resolvedName))
        {
            resolvedName = builder.Configuration["OpenTelemetry:ServiceName"];
        }

        if (string.IsNullOrWhiteSpace(resolvedName))
        {
            resolvedName = serviceName;
        }

        builder.Host.UseSerilog((context, services, configuration) =>
        {
            configuration
                .ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.With(new ActivityTraceEnricher())
                .WriteTo.Console(new CompactJsonFormatter());

            // TODO: Restore Loki sink when Serilog.Sinks.Loki stable release is available
            // var lokiEndpoint = context.Configuration["OpenTelemetry:LokiEndpoint"];
            // if (!string.IsNullOrWhiteSpace(lokiEndpoint))
            // {
            //     configuration.WriteTo.Loki(
            //         url: lokiEndpoint.TrimEnd('/'),
            //         labels: new Dictionary<string, string> { { "service", resolvedName } },
            //         propertiesAsLabels: new[] { "sourcecontext" });
            // }
        });

        var otlpEndpoint = ResolveOtlpEndpoint(builder.Configuration);

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(resolvedName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation(options =>
                    {
                        options.RecordException = true;
                        options.Filter = httpContext =>
                            !httpContext.Request.Path.StartsWithSegments("/health");
                    })
                    .AddHttpClientInstrumentation(options => options.RecordException = true)
                    .AddSqlClientInstrumentation(options => options.RecordException = true);

                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                {
                    tracing.AddOtlpExporter(options => options.Endpoint = new Uri(otlpEndpoint));
                }
                else if (builder.Environment.IsDevelopment())
                {
                    tracing.AddConsoleExporter();
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation();

                if (builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(otlpEndpoint))
                {
                    metrics.AddConsoleExporter();
                }
            });

        return builder;
    }

    public static WebApplication UseArtErpTraceHeaders(this WebApplication app)
    {
        app.UseMiddleware<TraceHeaderMiddleware>();
        return app;
    }

    private static string? ResolveOtlpEndpoint(IConfiguration configuration)
    {
        var endpoint = configuration["OpenTelemetry:OtlpEndpoint"];
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            endpoint = Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");
        }

        return string.IsNullOrWhiteSpace(endpoint) ? null : endpoint.Trim();
    }
}

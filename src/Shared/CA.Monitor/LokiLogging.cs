using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;

namespace CA.Monitor;

/// <summary>Configures the batched HTTP push of log events to Grafana Loki.</summary>
internal static class LokiLogging
{
    /// <summary>Path of the Loki push API.</summary>
    internal const string PushPath = "/loki/api/v1/push";

    /// <summary>Default name of the folder holding logs Loki has not accepted yet.</summary>
    private const string DefaultSpoolFolder = "logs";

    /// <summary>Solution file that marks the backend root when running from source.</summary>
    private const string SolutionFile = "ART.ERP.sln";

    /// <summary>Resolves the Loki base address from configuration.</summary>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>Loki base address, or null when Loki logging is disabled.</returns>
    internal static string? ResolveEndpoint(IConfiguration configuration)
    {
        var endpoint = FirstNonEmpty(
            configuration["Loki:Endpoint"],
            configuration["LOKI_ENDPOINT"],
            configuration["OpenTelemetry:LokiEndpoint"]);
        if (endpoint is null)
        {
            return null;
        }

        endpoint = endpoint.TrimEnd('/');
        if (endpoint.EndsWith(PushPath, StringComparison.OrdinalIgnoreCase))
        {
            endpoint = endpoint[..^PushPath.Length];
        }

        return endpoint;
    }

    /// <summary>Adds the Loki sink to a Serilog configuration.</summary>
    /// <param name="logger">Serilog configuration to extend.</param>
    /// <param name="configuration">Application configuration holding the <c>Loki</c> section.</param>
    /// <param name="endpoint">Loki base address.</param>
    /// <param name="serviceName">Service name used as the <c>service_name</c> label.</param>
    /// <param name="environment">Host environment of the service.</param>
    internal static void Configure(
        LoggerConfiguration logger,
        IConfiguration configuration,
        string endpoint,
        string serviceName,
        IHostEnvironment environment)
    {
        if (Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider")
        {
            return;
        }

        if (!Uri.TryCreate(endpoint + PushPath, UriKind.Absolute, out var pushUri)
            || (pushUri.Scheme != Uri.UriSchemeHttp && pushUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("Loki:Endpoint must be an absolute http or https URI.");
        }

        var section = configuration.GetSection("Loki");
        var options = new LokiSinkOptions
        {
            PushUri = pushUri,
            ServiceName = serviceName,
            Environment = environment.EnvironmentName,
            Username = section["Username"],
            Password = section["Password"],
            BatchSizeLimit = Math.Max(1, section.GetValue("BatchSizeLimit", 1000)),
            QueueLimit = Math.Max(1, section.GetValue("QueueLimit", 50_000)),
            Period = TimeSpan.FromSeconds(Math.Max(1, section.GetValue("PeriodSeconds", 1))),
            SpoolDirectory = Path.Combine(
                ResolveSpoolRoot(section["SpoolDirectory"], environment.ContentRootPath),
                SafeName(serviceName)),
            MaxSpoolBytes = Math.Max(1, section.GetValue("MaxSpoolMb", 512)) * 1024L * 1024L,
            MaxSpoolAge = TimeSpan.FromDays(Math.Max(1, section.GetValue("MaxSpoolDays", 7)))
        };

        logger.WriteTo.Sink(
            new LokiSink(options),
            section.GetValue("MinimumLevel", LogEventLevel.Information));
    }

    /// <summary>Resolves the folder that holds the pending logs of every service.</summary>
    /// <param name="configured">Configured folder, absolute or relative to the content root.</param>
    /// <param name="contentRoot">Content root of the service.</param>
    /// <returns>Absolute path of the folder.</returns>
    private static string ResolveSpoolRoot(string? configured, string contentRoot)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured.Trim(), contentRoot);
        }

        for (var dir = new DirectoryInfo(contentRoot); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, SolutionFile)))
            {
                return Path.Combine(dir.FullName, DefaultSpoolFolder);
            }
        }

        return Path.Combine(contentRoot, DefaultSpoolFolder);
    }

    /// <summary>Replaces characters that are invalid in file names.</summary>
    /// <param name="value">Service name.</param>
    /// <returns>File-system safe name.</returns>
    private static string SafeName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(value.Select(c => invalid.Contains(c) ? '_' : c));
    }

    /// <summary>Returns the first non-blank value, trimmed.</summary>
    /// <param name="values">Candidate values in priority order.</param>
    /// <returns>First non-blank value, or null.</returns>
    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();
}

/// <summary>Settings of <see cref="LokiSink"/>.</summary>
internal sealed class LokiSinkOptions
{
    /// <summary>Full Loki push URI.</summary>
    public required Uri PushUri { get; init; }

    /// <summary>Value of the <c>service_name</c> label.</summary>
    public required string ServiceName { get; init; }

    /// <summary>Value of the <c>environment</c> label.</summary>
    public required string Environment { get; init; }

    /// <summary>Optional basic-auth user.</summary>
    public string? Username { get; init; }

    /// <summary>Optional basic-auth password.</summary>
    public string? Password { get; init; }

    /// <summary>Maximum events per push.</summary>
    public int BatchSizeLimit { get; init; }

    /// <summary>Maximum events buffered in memory.</summary>
    public int QueueLimit { get; init; }

    /// <summary>Time to wait for a batch to fill.</summary>
    public TimeSpan Period { get; init; }

    /// <summary>Folder of this service for logs waiting to be pushed.</summary>
    public required string SpoolDirectory { get; init; }

    /// <summary>Maximum disk space used by pending logs.</summary>
    public long MaxSpoolBytes { get; init; }

    /// <summary>Maximum age of pending logs.</summary>
    public TimeSpan MaxSpoolAge { get; init; }
}

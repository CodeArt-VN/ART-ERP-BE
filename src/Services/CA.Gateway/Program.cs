global using System.Net.Security;
global using System.Security.Cryptography.X509Certificates;
using CA.Monitor;
using CA.Gateway;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.AddCaMonitor("CA.Gateway");

var corsPolicy = "CA.Gateway";
builder.Services.AddCors(options =>
{
    options.AddPolicy(corsPolicy, policy =>
    {
        policy.AllowAnyHeader();
        policy.AllowAnyMethod();
        policy.SetIsOriginAllowed(origin =>
        {
            var allowed = builder.Configuration.GetSection("Gateway:CorsOrigins").Get<string[]>() ?? [];
            return allowed.Any(o => string.Equals(origin, o, StringComparison.OrdinalIgnoreCase));
        });
    });
});

// Load routes from each artifacts/openapi/*.json file into the in-memory RouteTable
var openApiFiles = OpenApiCatalog.ResolveFiles(builder.Environment);
var routeTable = RouteTable.Load(openApiFiles);
builder.Services.AddSingleton(routeTable);

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ITenantLocator, CatalogTenantLocator>();
builder.Services.AddHttpClient("upstream", client =>
{
    client.Timeout = TimeSpan.FromMinutes(2);
}).ConfigurePrimaryHttpMessageHandler(_ => new SocketsHttpHandler
{
    AllowAutoRedirect = false,
    UseCookies = false,
    SslOptions = new SslClientAuthenticationOptions
    {
        RemoteCertificateValidationCallback = (sender, cert, chain, sslPolicyErrors) => true
    }
});

// HTTPS / TLS configuration
var httpsPort = builder.Configuration.GetValue<int?>("Gateway:HttpsPort");
if (httpsPort.HasValue)
{
    builder.WebHost.ConfigureKestrel(options =>
    {
        options.ListenAnyIP(httpsPort.Value, listenOptions =>
        {
            var certPath = builder.Configuration["Gateway:CertPath"];
            var certPassword = builder.Configuration["Gateway:CertPassword"];
            if (!string.IsNullOrWhiteSpace(certPath))
            {
                if (File.Exists(certPath))
                {
                    if (!string.IsNullOrWhiteSpace(certPassword))
                    {
                        listenOptions.UseHttps(certPath, certPassword);
                    }
                    else
                    {
                        listenOptions.UseHttps(certPath);
                    }
                }
            }
        });
    });
}

var app = builder.Build();

app.Logger.LogInformation("Loaded {RouteCount} routes from {FileCount} OpenAPI files in {Directory}",
    routeTable.Count, openApiFiles.Count, Path.GetDirectoryName(openApiFiles[0]));

app.UseArtErpTraceHeaders();

app.UseCors(corsPolicy);

// Rate limiting middleware (per-IP + per-TenantId)
app.UseMiddleware<RateLimitMiddleware>();

// HTTPS redirect
if (httpsPort.HasValue)
{
    app.UseHttpsRedirection();
}

app.UseMiddleware<ReverseProxyMiddleware>();
app.Run();

Log.CloseAndFlush();

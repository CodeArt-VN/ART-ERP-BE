global using System.Security.Cryptography.X509Certificates;
using CA.Gateway;
using Serilog;
using Serilog.Formatting.Compact;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, configuration) =>
{
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console(new CompactJsonFormatter());
});

var routes = builder.Configuration.GetSection("Gateway:NewBeRoutes").Get<string[]>() ?? [];
var domainRoutes = builder.Configuration.GetSection("Gateway:DomainRoutes").Get<Dictionary<string, bool>>() ?? [];
builder.Services.AddSingleton(new RouteTable(routes, domainRoutes));
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ITenantLocator, CatalogTenantLocator>();
builder.Services.AddHttpClient("upstream", client =>
{
    client.Timeout = TimeSpan.FromMinutes(2);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseCookies = false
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

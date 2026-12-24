using ART.ERP.Gateway;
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
builder.Services.AddSingleton(new RouteTable(routes));
builder.Services.AddHttpClient("upstream", client =>
{
    client.Timeout = TimeSpan.FromMinutes(2);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseCookies = false
});

var app = builder.Build();
app.UseMiddleware<ReverseProxyMiddleware>();
app.Run();

Log.CloseAndFlush();

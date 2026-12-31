using System.Reflection;
using CA.Auth;
using CA.DAL;
using CA.Monitor;
using CA.OSM.Infrastructure;
using CA.OSM.Middleware;
using Microsoft.Data.SqlClient;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.AddCaMonitor("CA.OSM");
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<OsmExceptionHandler>();
builder.Services.AddOpenApi(options =>
{
    var xmlPath = Path.Combine(AppContext.BaseDirectory, "CA.OSM.xml");
    if (File.Exists(xmlPath)) options.AddDocumentTransformer(new CA.Monitor.OpenApiXmlTransformer(xmlPath));
    options.AddDocumentTransformer(new CA.Monitor.OpenApiServiceTransformer("CA.OSM"));
});
builder.Services.AddCaDal();
builder.Services.AddCaAuth(builder.Configuration);
builder.Services.AddOsm(builder.Configuration);
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.PropertyNamingPolicy = null);

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseArtErpTraceHeaders();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseCaTenantContext();
app.UseOsmS2S();
app.UseOsmMiddleware();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" })).AllowAnonymous();
app.MapGet("/health", Ready).AllowAnonymous();
app.MapGet("/health/ready", Ready).AllowAnonymous();

app.MapCrudFeatures(typeof(Program).Assembly, "CA.OSM.Features", "/api/v1/OSM");

var featureMaps = typeof(Program).Assembly.GetTypes()
    .Where(t => t.Namespace is { } ns && (ns == "CA.OSM.Features" || ns.StartsWith("CA.OSM.Features.", StringComparison.Ordinal)))
    .Select(t => t.GetMethod("Map", BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly, [typeof(IEndpointRouteBuilder)]))
    .OfType<MethodInfo>()
    .OrderBy(m => m.DeclaringType!.FullName, StringComparer.Ordinal);
foreach (var map in featureMaps)
{
    map.Invoke(null, [app]);
}

app.MapOpenApi();

app.Run();
Log.CloseAndFlush();

/// <summary>Reports that the CA.OSM service is ready to accept requests.</summary>
/// <returns>A readiness response.</returns>
static IResult Ready() => Results.Ok(new { status = "ready" });

/// <summary>Entry point of CA.OSM.</summary>
public partial class Program;

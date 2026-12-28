using System.Reflection;
using CA.Auth;
using CA.DAL;
using CA.Monitor;
using Microsoft.Data.SqlClient;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.AddCaMonitor("CA.PM");
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options =>
{
    var xmlPath = Path.Combine(AppContext.BaseDirectory, "CA.PM.xml");
    if (File.Exists(xmlPath)) options.AddDocumentTransformer(new CA.Monitor.OpenApiXmlTransformer(xmlPath));
    options.AddDocumentTransformer(new CA.Monitor.OpenApiServiceTransformer("CA.PM"));
});
builder.Services.AddCaDal();
builder.Services.AddCaAuth(builder.Configuration);
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.PropertyNamingPolicy = null);

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();
app.UseArtErpTraceHeaders();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseCaTenantContext();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" })).AllowAnonymous();
app.MapGet("/health", Ready).AllowAnonymous();
app.MapGet("/health/ready", Ready).AllowAnonymous();

app.MapCrudFeatures(typeof(Program).Assembly, "CA.PM.Features", "/api/v1/PM");

var featureMaps = typeof(Program).Assembly.GetTypes()
    .Where(t => t.Namespace is { } ns && (ns == "CA.PM.Features" || ns.StartsWith("CA.PM.Features.", StringComparison.Ordinal)))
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

static async Task<IResult> Ready(IConfiguration config, CancellationToken cancellationToken)
{
    var cs = config.GetConnectionString("Default") ?? config.GetConnectionString("Catalog");
    if (string.IsNullOrWhiteSpace(cs))
    {
        return Results.Json(new { status = "unready" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    try
    {
        await using var connection = new SqlConnection(cs);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        await command.ExecuteScalarAsync(cancellationToken);
        return Results.Ok(new { status = "ready" });
    }
    catch
    {
        return Results.Json(new { status = "unready" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}

public partial class Program;

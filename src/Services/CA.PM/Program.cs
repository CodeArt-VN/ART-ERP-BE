using CA.DAL;
using CA.Monitor;
using CA.PM.Auth;
using CA.PM.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.SqlClient;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.AddCaMonitor("CA.PM");
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = null;
});

var xmlPath = Path.Combine(AppContext.BaseDirectory, "CA.PM.xml");
builder.Services.AddOpenApi(options =>
{
    if (File.Exists(xmlPath)) options.AddDocumentTransformer(new CA.Monitor.OpenApiXmlTransformer(xmlPath));
    options.AddDocumentTransformer(new CA.Monitor.OpenApiServiceTransformer("CA.PM"));
});
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.PropertyNamingPolicy = null);
builder.Services.AddProblemDetails();
builder.Services.AddCaDal();
builder.Services.AddSingleton<PMData>();
builder.Services.AddPmAuth(builder.Configuration);

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();
app.UseArtErpTraceHeaders();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseCaTenantContext();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" })).AllowAnonymous();
app.MapGet("/health/ready", Ready).AllowAnonymous();
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

// Auto-discover all Features with static Map(IEndpointRouteBuilder) method
foreach (var type in typeof(Program).Assembly.GetTypes()
    .Where(t => t.Namespace == "CA.PM.Features" && !t.IsAbstract && !t.IsInterface)
    .Where(t => t.GetMethod("Map", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, [typeof(IEndpointRouteBuilder)], null) is not null))
{
    var map = type.GetMethod("Map")!;
    if (map.ReturnType == typeof(Task))
        await (Task)map.Invoke(null, [app])!;
    else
        map.Invoke(null, [app]);
}

app.MapOpenApi();
app.Run();
Log.CloseAndFlush();

static async Task<IResult> Ready(IConfiguration config, CancellationToken cancellationToken)
{
    var cs = config.GetConnectionString("Default") ?? config.GetConnectionString("Catalog");
    if (string.IsNullOrWhiteSpace(cs))
        return Results.Json(new { status = "unready" }, statusCode: StatusCodes.Status503ServiceUnavailable);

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

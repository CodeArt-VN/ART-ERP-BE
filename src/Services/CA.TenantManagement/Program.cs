using System.Reflection;
using System.Text;
using CA.Monitor;
using CA.TenantManagement.Auth;
using CA.TenantManagement.Data;
using CA.TenantManagement.Seed;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.SqlClient;
using Microsoft.IdentityModel.Tokens;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.AddCaMonitor("CA.TenantManagement");

builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.PropertyNamingPolicy = null);
builder.Services.AddSingleton<CatalogSql>();
builder.Services.AddSingleton<CatalogStore>();
builder.Services.AddSingleton<ManageJwt>();
builder.Services.AddSingleton<IRefreshTokenStore, MemoryRefreshTokenStore>();
builder.Services.AddHostedService<DevClientKeySeeder>();
builder.Services.AddSingleton<ManageData>();

var xmlPath = Path.Combine(AppContext.BaseDirectory, "CA.TenantManagement.xml");
builder.Services.AddOpenApi(options =>
{
    if (File.Exists(xmlPath)) options.AddDocumentTransformer(new CA.Monitor.OpenApiXmlTransformer(xmlPath));
    options.AddDocumentTransformer(new CA.Monitor.OpenApiServiceTransformer("CA.TenantManagement"));
});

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

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("Jwt:Issuer is not configured.");
var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("Jwt:Audience is not configured.");
var jwtSecret = builder.Configuration["Jwt:SecretKey"];
if (string.IsNullOrWhiteSpace(jwtSecret) || Encoding.UTF8.GetByteCount(jwtSecret) < 16)
{
    throw new InvalidOperationException("Jwt:SecretKey must be at least 16 bytes.");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                var scope = context.Principal?.FindFirst("scope")?.Value;
                if (!string.Equals(scope, "tenant-manage", StringComparison.Ordinal))
                {
                    context.Fail("Invalid scope.");
                }
                return Task.CompletedTask;
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new
                {
                    Status = 401,
                    Title = "Unauthorized",
                    Detail = "Missing or invalid access token."
                });
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

var app = builder.Build();
app.UseArtErpTraceHeaders();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" })).AllowAnonymous();
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapGet("/health/ready", Ready).AllowAnonymous();

var featureMaps = typeof(Program).Assembly.GetTypes()
    .Where(t => t.Namespace is { } ns && (ns == "CA.TenantManagement.Features" || ns.StartsWith("CA.TenantManagement.Features.", StringComparison.Ordinal)))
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
    var cs = config.GetConnectionString("Catalog");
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

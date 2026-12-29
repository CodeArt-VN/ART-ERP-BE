using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using CA.DAL;
using CA.Identity.Auth;
using CA.Identity.Infrastructure;
using CA.Identity.Middleware;
using CA.Monitor;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.IdentityModel.Tokens;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.AddCaMonitor("CA.Identity");

builder.Services.AddOpenApi(options =>
{
    var xmlPath = Path.Combine(AppContext.BaseDirectory, "CA.Identity.xml");
    if (File.Exists(xmlPath)) options.AddDocumentTransformer(new CA.Monitor.OpenApiXmlTransformer(xmlPath));
    options.AddDocumentTransformer(new CA.Monitor.OpenApiServiceTransformer("CA.Identity"));
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProblemDetailsExceptionHandler>();
builder.Services.AddCaDal();
builder.Services.AddArtErpAuth(builder.Configuration);
builder.Services.AddMfa(builder.Configuration);

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? [];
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
if (string.IsNullOrWhiteSpace(jwtSecret))
{
    throw new InvalidOperationException("Jwt:SecretKey is not configured.");
}

if (Encoding.UTF8.GetByteCount(jwtSecret) < JwtTokenService.MinSecretKeyBytes)
{
    throw new InvalidOperationException($"Jwt:SecretKey must be at least {JwtTokenService.MinSecretKeyBytes} bytes for HS256.");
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
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var http = context.HttpContext;
                var tenant = http.Request.Headers[RequestTenantContext.HeaderName].FirstOrDefault();
                if (string.IsNullOrWhiteSpace(tenant)) tenant = http.Request.Headers[RequestTenantContext.LegacyHeaderName].FirstOrDefault();
                var claim = context.Principal?.FindFirst(JwtTokenService.TenantClaim)?.Value;

                // Missing or mismatched tenants are rejected by the tenant middleware.
                if (string.IsNullOrWhiteSpace(tenant) || !string.Equals(tenant.Trim(), claim, StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(claim)) context.Fail("Token has no tenant.");
                    return;
                }

                var auth = http.RequestServices.GetRequiredService<AuthService>();
                if (!await auth.IsSessionValidAsync(context.Principal!, http.RequestAborted))
                {
                    context.Fail("Session is no longer valid.");
                }
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = StatusCodes.Status401Unauthorized,
                    Title = "Unauthorized",
                    Detail = "Missing or invalid access token.",
                    Instance = context.Request.Path
                });
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Forbidden",
                    Detail = "The current user is not allowed to access this resource.",
                    Instance = context.Request.Path
                });
            }
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
    options.AddPolicy(MfaServiceCollectionExtensions.StepUpPolicy, policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
        {
            if (context.Resource is not HttpContext http) return false;
            var issuer = http.RequestServices.GetRequiredService<JwtTokenIssuer>();
            var maxAge = TimeSpan.FromSeconds(Math.Clamp(builder.Configuration.GetValue("Mfa:StepUp:MaxAgeSeconds", 300), 60, 900));
            return issuer.Satisfies(context.User, AuthLevels.StepUp, maxAge);
        }));
});

var permitLimit = builder.Configuration.GetValue("RateLimiting:PermitLimit", 100);
var windowSeconds = builder.Configuration.GetValue("RateLimiting:WindowSeconds", 60);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
    {
        var user = httpContext.User;
        var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        string partitionKey;
        if (user.Identity?.IsAuthenticated == true && !string.IsNullOrEmpty(userId))
        {
            var tenantId = user.FindFirst(JwtTokenService.TenantClaim)?.Value ?? string.Empty;
            partitionKey = $"user:{tenantId}:{userId}";
        }
        else
        {
            var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
            partitionKey = $"ip:{ip}";
        }

        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, permitLimit),
            Window = TimeSpan.FromSeconds(Math.Max(1, windowSeconds)),
            QueueLimit = 0
        });
    });
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too many requests",
            Detail = "Rate limit exceeded. Try again later.",
            Instance = context.HttpContext.Request.Path
        }, cancellationToken);
    };
});

var app = builder.Build();

app.UseArtErpTraceHeaders();
app.UseMiddleware<RequestResponseLoggingMiddleware>();
app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseCaTenantContext();

app.MapGet("/health/live", Live).AllowAnonymous().DisableRateLimiting();
app.MapGet("/health", Live).AllowAnonymous().DisableRateLimiting();
app.MapGet("/health/ready", Ready).AllowAnonymous().DisableRateLimiting();

MapFeatures(app);
app.MapCrudFeatures(typeof(Program).Assembly, "CA.Identity.Features", "/api/v1/Identity");

app.MapOpenApi();

app.Run();

Log.CloseAndFlush();

/// <summary>Entry point of the Identity service.</summary>
public partial class Program
{
    /// <summary>Registers every feature under <c>CA.Identity.Features</c> that declares <c>Map(IEndpointRouteBuilder)</c>.</summary>
    /// <param name="app">Route builder that receives the feature endpoints.</param>
    private static void MapFeatures(IEndpointRouteBuilder app)
    {
        const string root = "CA.Identity.Features";
        foreach (var type in typeof(Program).Assembly.GetTypes())
        {
            var ns = type.Namespace;
            if (ns is null
                || (ns != root && !ns.StartsWith(root + ".", StringComparison.Ordinal))
                || type.IsInterface
                || type.ContainsGenericParameters)
            {
                continue;
            }

            var map = type.GetMethod(
                "Map",
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                [typeof(IEndpointRouteBuilder)],
                modifiers: null);
            map?.Invoke(null, [app]);
        }
    }

    /// <summary>Reports that the Identity service process is running.</summary>
    /// <returns>A liveness response.</returns>
    /// <response code="200">The service is alive.</response>
    private static IResult Live() => Results.Ok(new { status = "live" });

    /// <summary>Reports whether the Identity service can reach its database.</summary>
    /// <param name="config">Application configuration holding the connection strings.</param>
    /// <param name="cancellationToken">Cancels the database check.</param>
    /// <returns>A readiness response.</returns>
    /// <response code="200">The database is reachable.</response>
    /// <response code="503">The database is not configured or unreachable.</response>
    private static async Task<IResult> Ready(IConfiguration config, CancellationToken cancellationToken)
    {
        var cs = config.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(cs))
        {
            cs = config.GetConnectionString("Catalog");
        }

        if (string.IsNullOrWhiteSpace(cs))
        {
            return Results.Json(new { status = "unready" }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        try
        {
            var builder = new SqlConnectionStringBuilder(cs) { ConnectTimeout = 5 };
            await using var connection = new SqlConnection(builder.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            command.CommandTimeout = 5;
            await command.ExecuteScalarAsync(cancellationToken);
            return Results.Ok(new { status = "ready" });
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or ArgumentException)
        {
            return Results.Json(new { status = "unready" }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}

using System.Linq;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;

namespace CA.Auth;

/// <summary>Standard claim names used across ART-ERP services.</summary>
public static class ClaimsNames
{
    /// <summary>User identifier claim.</summary>
    public const string UserId = "sub";

    /// <summary>Tenant identifier claim.</summary>
    public const string TenantId = "tenant_id";

    /// <summary>User roles claim.</summary>
    public const string Roles = "roles";

    /// <summary>User scopes claim.</summary>
    public const string Scopes = "scope";

    /// <summary>User name claim.</summary>
    public const string UserName = "name";

    /// <summary>Name identifier claim.</summary>
    public const string NameId = ClaimTypes.NameIdentifier;
}

/// <summary>Extension methods for reading standard ART-ERP claims from <see cref="ClaimsPrincipal"/>.</summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>Returns the authenticated user identifier, or null if absent.</summary>
    public static string? GetUserId(this ClaimsPrincipal user)
        => user.FindFirst(ClaimsNames.UserId)?.Value;

    /// <summary>Returns the tenant identifier from claim, or null if absent.</summary>
    public static string? GetTenantId(this ClaimsPrincipal user)
        => user.FindFirst(ClaimsNames.TenantId)?.Value;

    /// <summary>Returns all role claims.</summary>
    public static string[] GetRoles(this ClaimsPrincipal user)
        => user.FindAll(ClaimsNames.Roles).Select(c => c.Value).ToArray();

    /// <summary>Returns all scope claims (space-separated string split into array).</summary>
    public static string[] GetScopes(this ClaimsPrincipal user)
        => user.FindFirst(ClaimsNames.Scopes)?.Value?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];

    /// <summary>Returns the authenticated user name, or null if absent.</summary>
    public static string? GetUserName(this ClaimsPrincipal user)
        => user.FindFirst(ClaimsNames.UserName)?.Value;
}

/// <summary>Extension methods to register JWT Bearer authentication for ART-ERP services.</summary>
public static class CaAuthExtensions
{
    /// <summary>Adds JWT Bearer authentication with tenant validation and default authorization policy.</summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Configuration holding the <c>Jwt</c> section (<c>Issuer</c>, <c>Audience</c>, <c>SecretKey</c>).</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddCaAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var issuer = configuration["Jwt:Issuer"]
            ?? throw new InvalidOperationException("Jwt:Issuer is not configured.");
        var audience = configuration["Jwt:Audience"]
            ?? throw new InvalidOperationException("Jwt:Audience is not configured.");
        var secret = configuration["Jwt:SecretKey"];

        if (string.IsNullOrWhiteSpace(secret))
            throw new InvalidOperationException("Jwt:SecretKey is not configured.");

        var secretBytes = Encoding.UTF8.GetBytes(secret);
        if (secretBytes.Length < 32)
            throw new InvalidOperationException("Jwt:SecretKey must be at least 32 bytes for HS256.");

        var key = new SymmetricSecurityKey(secretBytes);

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = issuer,
                    ValidAudience = audience,
                    IssuerSigningKey = key,
                    ClockSkew = TimeSpan.FromMinutes(1)
                };

                options.Events = new JwtBearerEvents
                {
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

        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();
        });

        return services;
    }
}

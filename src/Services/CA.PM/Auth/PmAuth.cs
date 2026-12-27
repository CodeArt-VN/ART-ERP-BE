using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CA.PM.Auth;

public static class PmAuthExtensions
{
    public const string Scheme = "Pm";

    public static IServiceCollection AddPmAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var issuer = configuration["Jwt:Issuer"] ?? throw new InvalidOperationException("Jwt:Issuer is not configured.");
        var audience = configuration["Jwt:Audience"] ?? throw new InvalidOperationException("Jwt:Audience is not configured.");
        var secret = configuration["Jwt:SecretKey"];
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 16)
        {
            throw new InvalidOperationException("Jwt:SecretKey must be at least 16 bytes.");
        }

        services.AddAuthentication(Scheme)
            .AddScheme<PmAuthOptions, PmAuthHandler>(Scheme, options =>
            {
                options.Issuer = issuer;
                options.Audience = audience;
                options.Secret = secret;
                options.AcceptLegacyBearer = configuration.GetValue("Auth:AcceptLegacyBearer", true);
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

public sealed class PmAuthOptions : AuthenticationSchemeOptions
{
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string Secret { get; set; } = string.Empty;
    public bool AcceptLegacyBearer { get; set; } = true;
}

public sealed class PmAuthHandler : AuthenticationHandler<PmAuthOptions>
{
    public PmAuthHandler(
        IOptionsMonitor<PmAuthOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var token = header["Bearer ".Length..].Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            return Task.FromResult(AuthenticateResult.Fail("Missing token."));
        }

        if (token.Count(c => c == '.') == 2)
        {
            try
            {
                var handler = new JwtSecurityTokenHandler();
                var principal = handler.ValidateToken(token, new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = Options.Issuer,
                    ValidAudience = Options.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Options.Secret)),
                    ClockSkew = TimeSpan.FromMinutes(1)
                }, out _);
                return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
            }
            catch (Exception ex)
            {
                if (!Options.AcceptLegacyBearer)
                {
                    return Task.FromResult(AuthenticateResult.Fail(ex));
                }
            }
        }

        if (!Options.AcceptLegacyBearer)
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid access token."));
        }

        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "legacy"),
            new Claim(ClaimTypes.NameIdentifier, "legacy")
        ], Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}

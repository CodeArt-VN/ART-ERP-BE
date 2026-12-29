using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace CA.Identity.Infrastructure;

/// <summary>Creates signed JWT access tokens for authenticated users.</summary>
public sealed class JwtTokenService
{
    /// <summary>Claim that carries the tenant the token was issued for.</summary>
    public const string TenantClaim = "tenant_id";

    /// <summary>Minimum signing key length in bytes for HS256.</summary>
    public const int MinSecretKeyBytes = 32;

    private readonly IConfiguration _configuration;

    /// <summary>Creates the token service.</summary>
    /// <param name="configuration">Configuration holding the <c>Jwt</c> section.</param>
    public JwtTokenService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <summary>Access token lifetime in minutes.</summary>
    public int AccessTokenMinutes => _configuration.GetValue("Jwt:AccessTokenMinutes", 30);

    /// <summary>Refresh token lifetime in days.</summary>
    public int RefreshTokenDays => _configuration.GetValue("Jwt:RefreshTokenDays", 7);

    /// <summary>Creates an access token bound to <paramref name="tenantId"/>.</summary>
    /// <param name="user">Authenticated user.</param>
    /// <param name="tenantId">Tenant the user signed in to.</param>
    /// <returns>The serialized JWT.</returns>
    public string CreateAccessToken(UserAccount user, string tenantId)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        var issuer = _configuration["Jwt:Issuer"] ?? throw new InvalidOperationException("Jwt:Issuer is not configured.");
        var audience = _configuration["Jwt:Audience"] ?? throw new InvalidOperationException("Jwt:Audience is not configured.");
        var secret = _configuration["Jwt:SecretKey"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new InvalidOperationException("Jwt:SecretKey is not configured.");
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expires = DateTime.UtcNow.AddMinutes(Math.Max(1, AccessTokenMinutes));
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id),
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim(JwtRegisteredClaimNames.UniqueName, user.UserName),
            new Claim(TenantClaim, tenantId.Trim()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new Claim("ver", string.Empty)
        };

        var token = new JwtSecurityToken(
            issuer,
            audience,
            claims,
            notBefore: DateTime.UtcNow,
            expires: expires,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

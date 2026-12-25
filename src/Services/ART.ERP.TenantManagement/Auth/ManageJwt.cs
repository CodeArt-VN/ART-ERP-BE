using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace ART.ERP.TenantManagement.Auth;

public sealed class ManageJwt
{
    private readonly IConfiguration _configuration;

    public ManageJwt(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public int AccessTokenMinutes => _configuration.GetValue("Jwt:AccessTokenMinutes", 30);

    public int RefreshTokenDays => _configuration.GetValue("Jwt:RefreshTokenDays", 7);

    public string CreateAccessToken(int tenantId, int clientKeyId)
    {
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
            new Claim("tenant_id", tenantId.ToString()),
            new Claim("client_key_id", clientKeyId.ToString()),
            new Claim("scope", "tenant-manage"),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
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

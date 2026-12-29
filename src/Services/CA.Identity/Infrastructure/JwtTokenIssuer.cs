using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace CA.Identity.Infrastructure;

/// <summary>Authentication method reference values for the <c>amr</c> claim.</summary>
public static class AuthMethods
{
    /// <summary>Password.</summary>
    public const string Password = "pwd";

    /// <summary>One-time password.</summary>
    public const string Otp = "otp";

    /// <summary>Proof of possession of a hardware-secured key.</summary>
    public const string HardwareKey = "hwk";

    /// <summary>Proof of possession of a software-secured key.</summary>
    public const string SoftwareKey = "swk";

    /// <summary>User verification performed by the authenticator.</summary>
    public const string UserPresence = "user";

    /// <summary>Push approval on a bound device.</summary>
    public const string Push = "push";

    /// <summary>Recovery code.</summary>
    public const string RecoveryCode = "recovery";

    /// <summary>Multiple factors were used.</summary>
    public const string MultiFactor = "mfa";

    /// <summary>Maps an MFA factor to its <c>amr</c> value.</summary>
    /// <param name="factor">Verified factor.</param>
    /// <returns>The <c>amr</c> value.</returns>
    public static string For(MfaFactorType factor) => factor switch
    {
        MfaFactorType.WebAuthn => HardwareKey,
        MfaFactorType.Totp or MfaFactorType.EmailOtp => Otp,
        MfaFactorType.Push => Push,
        MfaFactorType.RecoveryCode => RecoveryCode,
        _ => throw new ArgumentOutOfRangeException(nameof(factor))
    };
}

/// <summary>Authentication context class reference values for the <c>acr</c> claim.</summary>
public static class AuthLevels
{
    /// <summary>Single factor.</summary>
    public const string SingleFactor = "urn:art-erp:acr:1fa";

    /// <summary>Multi-factor.</summary>
    public const string MultiFactor = "urn:art-erp:acr:mfa";

    /// <summary>Recently re-verified for a sensitive operation.</summary>
    public const string StepUp = "urn:art-erp:acr:stepup";

    /// <summary>Returns the rank of an assurance level.</summary>
    /// <param name="acr">Assurance level.</param>
    /// <returns>A positive rank, or 0 when unknown.</returns>
    public static int Rank(string? acr) => acr switch
    {
        SingleFactor => 1,
        MultiFactor => 2,
        StepUp => 3,
        _ => 0
    };
}

/// <summary>User an access token is issued for.</summary>
/// <param name="UserId">User identifier.</param>
/// <param name="UserName">Login name.</param>
/// <param name="SecurityStamp">Current security stamp of the user.</param>
/// <param name="Roles">Role codes assigned to the user.</param>
public sealed record TokenSubject(string UserId, string UserName, string SecurityStamp, IReadOnlyList<string>? Roles = null);

/// <summary>Authentication context carried by an access token.</summary>
/// <param name="Methods">Completed authentication methods (<c>amr</c>).</param>
/// <param name="Acr">Assurance level (<c>acr</c>).</param>
/// <param name="AuthTime">Time the user authenticated (<c>auth_time</c>).</param>
/// <param name="SessionId">Session identifier shared across refreshes.</param>
public sealed record AuthContext(IReadOnlyList<string> Methods, string Acr, DateTimeOffset AuthTime, string SessionId);

/// <summary>Issued access token.</summary>
/// <param name="Token">Serialized JWT.</param>
/// <param name="TokenId">Value of the <c>jti</c> claim.</param>
/// <param name="ExpiresAt">Expiry time.</param>
public sealed record IssuedAccessToken(string Token, string TokenId, DateTimeOffset ExpiresAt)
{
    /// <summary>Describes the token without revealing it.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"IssuedAccessToken {{ TokenId = {TokenId}, ExpiresAt = {ExpiresAt:O} }}";
}

/// <summary>Mints access tokens that carry <c>amr</c>, <c>acr</c>, and <c>auth_time</c>.</summary>
public sealed class JwtTokenIssuer
{
    /// <summary>Authentication methods claim.</summary>
    public const string AmrClaim = "amr";

    /// <summary>Assurance level claim.</summary>
    public const string AcrClaim = "acr";

    /// <summary>Authentication time claim, in Unix seconds.</summary>
    public const string AuthTimeClaim = "auth_time";

    /// <summary>Security stamp claim.</summary>
    public const string SecurityStampClaim = "security_stamp";

    /// <summary>Security stamp version claim required by the Identity plan.</summary>
    public const string VersionClaim = "ver";

    /// <summary>Session identifier claim.</summary>
    public const string SessionClaim = "sid";

    // Default inbound claim mapping of the JWT bearer handler.
    private const string MappedAmrClaim = "http://schemas.microsoft.com/claims/authnmethodsreferences";
    private const string MappedAcrClaim = "http://schemas.microsoft.com/claims/authnclassreference";

    private readonly IConfiguration _configuration;
    private readonly TimeProvider _time;

    /// <summary>Creates the issuer.</summary>
    /// <param name="configuration">Configuration holding the <c>Jwt</c> section.</param>
    /// <param name="time">Clock used for token lifetimes.</param>
    public JwtTokenIssuer(IConfiguration configuration, TimeProvider? time = null)
    {
        _configuration = configuration;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Default access token lifetime.</summary>
    public TimeSpan AccessTokenLifetime => TimeSpan.FromMinutes(Math.Max(1, _configuration.GetValue("Jwt:AccessTokenMinutes", 30)));

    /// <summary>Refresh token lifetime.</summary>
    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(Math.Max(1, _configuration.GetValue("Jwt:RefreshTokenDays", 7)));

    /// <summary>Lifetime of a step-up access token.</summary>
    public TimeSpan StepUpTokenLifetime => TimeSpan.FromMinutes(Math.Clamp(_configuration.GetValue("Mfa:StepUp:TokenMinutes", 5), 1, 15));

    /// <summary>Mints an access token. Call only after every required factor has been verified.</summary>
    /// <param name="tenantId">Tenant of the current request, written to the tenant claim.</param>
    /// <param name="subject">User the token is issued for.</param>
    /// <param name="context">Verified authentication context.</param>
    /// <param name="lifetime">Optional lifetime override.</param>
    /// <returns>The issued access token.</returns>
    public IssuedAccessToken Issue(string tenantId, TokenSubject subject, AuthContext context, TimeSpan? lifetime = null)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject.UserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject.UserName);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject.SecurityStamp);
        ArgumentException.ThrowIfNullOrWhiteSpace(context.SessionId);

        var methods = context.Methods.Where(m => !string.IsNullOrWhiteSpace(m)).Distinct(StringComparer.Ordinal).ToArray();
        if (methods.Length == 0)
        {
            throw new ArgumentException("At least one authentication method is required.", nameof(context));
        }

        var rank = AuthLevels.Rank(context.Acr);
        if (rank == 0)
        {
            throw new ArgumentException("Unknown assurance level.", nameof(context));
        }

        if (rank >= AuthLevels.Rank(AuthLevels.MultiFactor) && !methods.Contains(AuthMethods.MultiFactor))
        {
            throw new ArgumentException("A multi-factor assurance level requires the mfa authentication method.", nameof(context));
        }

        var now = _time.GetUtcNow();
        if (context.AuthTime > now.AddMinutes(1))
        {
            throw new ArgumentException("Authentication time cannot be in the future.", nameof(context));
        }

        var duration = lifetime ?? (context.Acr == AuthLevels.StepUp ? StepUpTokenLifetime : AccessTokenLifetime);
        if (duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(lifetime), "Token lifetime must be positive.");
        }

        var issuer = _configuration["Jwt:Issuer"] ?? throw new InvalidOperationException("Jwt:Issuer is not configured.");
        var audience = _configuration["Jwt:Audience"] ?? throw new InvalidOperationException("Jwt:Audience is not configured.");
        var secret = _configuration["Jwt:SecretKey"];
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < JwtTokenService.MinSecretKeyBytes)
        {
            throw new InvalidOperationException($"Jwt:SecretKey must be at least {JwtTokenService.MinSecretKeyBytes} bytes for HS256.");
        }

        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)), SecurityAlgorithms.HmacSha256);
        var tokenId = Guid.NewGuid().ToString("N");
        var expires = now.Add(duration);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, subject.UserId),
            new Claim(ClaimTypes.NameIdentifier, subject.UserId),
            new Claim(ClaimTypes.Name, subject.UserName),
            new Claim(JwtRegisteredClaimNames.UniqueName, subject.UserName),
            new Claim(JwtTokenService.TenantClaim, tenantId.Trim()),
            new Claim(JwtRegisteredClaimNames.Jti, tokenId),
            new Claim(SessionClaim, context.SessionId),
            new Claim(SecurityStampClaim, subject.SecurityStamp),
            new Claim(VersionClaim, subject.SecurityStamp),
            new Claim(AcrClaim, context.Acr)
        };

        var token = new JwtSecurityToken(issuer, audience, claims, now.UtcDateTime, expires.UtcDateTime, credentials);
        foreach (var role in subject.Roles ?? [])
        {
            if (!string.IsNullOrWhiteSpace(role)) token.Payload.AddClaim(new Claim("role", role));
        }

        token.Payload[AmrClaim] = methods;
        token.Payload[AuthTimeClaim] = context.AuthTime.ToUnixTimeSeconds();
        token.Payload[JwtRegisteredClaimNames.Iat] = now.ToUnixTimeSeconds();

        return new IssuedAccessToken(new JwtSecurityTokenHandler().WriteToken(token), tokenId, expires);
    }

    /// <summary>Reads the authentication context from a validated principal.</summary>
    /// <param name="principal">Validated principal.</param>
    /// <returns>The context, or <see langword="null"/> when the MFA claims are missing.</returns>
    public static AuthContext? ReadContext(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var methods = principal.FindAll(AmrClaim)
            .Concat(principal.FindAll(MappedAmrClaim))
            .Select(c => c.Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var acr = principal.FindFirst(AcrClaim)?.Value ?? principal.FindFirst(MappedAcrClaim)?.Value;
        var sessionId = principal.FindFirst(SessionClaim)?.Value ?? principal.FindFirst(ClaimTypes.Sid)?.Value;
        var authTime = principal.FindFirst(AuthTimeClaim)?.Value
            ?? principal.FindFirst(ClaimTypes.AuthenticationInstant)?.Value;

        if (methods.Length == 0
            || AuthLevels.Rank(acr) == 0
            || string.IsNullOrEmpty(sessionId)
            || !long.TryParse(authTime, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return null;
        }

        return new AuthContext(methods, acr!, DateTimeOffset.FromUnixTimeSeconds(seconds), sessionId);
    }

    /// <summary>Checks whether a principal meets an assurance level and, optionally, a maximum age.</summary>
    /// <param name="principal">Validated principal.</param>
    /// <param name="requiredAcr">Minimum assurance level.</param>
    /// <param name="maxAge">Maximum time since <c>auth_time</c>, if any.</param>
    /// <returns><see langword="true"/> when the principal satisfies the requirement.</returns>
    public bool Satisfies(ClaimsPrincipal principal, string requiredAcr, TimeSpan? maxAge = null)
    {
        var required = AuthLevels.Rank(requiredAcr);
        var context = ReadContext(principal);
        if (required == 0 || context is null || AuthLevels.Rank(context.Acr) < required)
        {
            return false;
        }

        return maxAge is null || _time.GetUtcNow() - context.AuthTime <= maxAge.Value;
    }
}

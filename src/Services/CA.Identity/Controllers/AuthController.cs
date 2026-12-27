using CA.Identity.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;

namespace CA.Identity.Controllers;

/// <summary>Authentication endpoint for user login, token refresh and logout.</summary>
/// <remarks>Supports password grant via OAuth2-style /token endpoint and standard login/refresh/logout flows.</remarks>
[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly IUserAccountStore _users;
    private readonly PasswordPolicy _passwordPolicy;
    private readonly JwtTokenService _jwt;
    private readonly IRefreshTokenStore _refreshTokens;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        IUserAccountStore users,
        PasswordPolicy passwordPolicy,
        JwtTokenService jwt,
        IRefreshTokenStore refreshTokens,
        ILogger<AuthController> logger)
    {
        _users = users;
        _passwordPolicy = passwordPolicy;
        _jwt = jwt;
        _refreshTokens = refreshTokens;
        _logger = logger;
    }

    /// <summary>Request payload for login.</summary>
    public sealed class LoginRequest
    {
        /// <summary>User name (required).</summary>
        public string UserName { get; set; } = string.Empty;

        /// <summary>Password (required).</summary>
        public string Password { get; set; } = string.Empty;
    }

    /// <summary>Request payload for token refresh.</summary>
    public sealed class RefreshRequest
    {
        /// <summary>Refresh token string (required).</summary>
        public string RefreshToken { get; set; } = string.Empty;
    }

    /// <summary>Response containing JWT access and refresh tokens.</summary>
    public sealed class TokenResponse
    {
        /// <summary>The signed JWT access token.</summary>
        public string AccessToken { get; set; } = string.Empty;

        /// <summary>Opaque refresh token for obtaining new access tokens.</summary>
        public string RefreshToken { get; set; } = string.Empty;

        /// <summary>Token type, always "Bearer".</summary>
        public string TokenType { get; set; } = "Bearer";

        /// <summary>Access token lifetime in seconds.</summary>
        public int ExpiresIn { get; set; }
    }

    /// <summary>Get the active password policy configuration.</summary>
    [HttpGet("password-policy")]
    [AllowAnonymous]
    public IActionResult GetPasswordPolicy() => Ok(_passwordPolicy.Options);

    /// <summary>Validate a candidate password against the configured policy.</summary>
    [HttpPost("password-policy/validate")]
    [AllowAnonymous]
    public IActionResult ValidatePassword([FromBody] LoginRequest request)
    {
        var errors = _passwordPolicy.Validate(request.Password);
        if (errors.Count > 0)
        {
            return BadRequest(new { errors });
        }

        return Ok(new { valid = true });
    }

    /// <summary>Authenticate with user name and password to receive access + refresh tokens.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<TokenResponse>> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrEmpty(request.Password))
        {
            return UnauthorizedProblem("Invalid user name or password.");
        }

        UserAccount? user;
        try
        {
            user = await _users.FindByUserNameAsync(request.UserName.Trim(), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Login store failed");
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Login store unavailable");
        }

        if (user is null || !PasswordHasher.Verify(request.Password, user.PasswordHash))
        {
            return UnauthorizedProblem("Invalid user name or password.");
        }

        return Ok(IssueTokens(user));
    }

    /// <summary>Exchange a valid refresh token for new access + refresh tokens.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    public ActionResult<TokenResponse> Refresh([FromBody] RefreshRequest request)
    {
        if (!_refreshTokens.TryRedeem(request.RefreshToken, out var record))
        {
            return UnauthorizedProblem("Invalid refresh token.");
        }

        _refreshTokens.Revoke(request.RefreshToken);
        var user = new UserAccount { Id = record.UserId, UserName = record.UserName };
        return Ok(IssueTokens(user));
    }

    /// <summary>Revoke refresh tokens to log the user out.</summary>
    [HttpPost("logout")]
    [Authorize]
    public IActionResult Logout([FromBody] RefreshRequest? request)
    {
        if (!string.IsNullOrWhiteSpace(request?.RefreshToken))
        {
            _refreshTokens.Revoke(request.RefreshToken);
        }

        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!string.IsNullOrEmpty(userId))
        {
            _refreshTokens.RevokeAllForUser(userId);
        }

        return NoContent();
    }

    /// <summary>OAuth2 password grant: exchange credentials for access + refresh tokens.</summary>
    [HttpPost("token")]
    [AllowAnonymous]
    public async Task<ActionResult<TokenResponse>> Token(
        [FromForm] string grant_type,
        [FromForm] string? username,
        [FromForm] string? password,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(grant_type, "password", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(username)
            || string.IsNullOrEmpty(password))
        {
            return UnauthorizedProblem("Missing or invalid credentials.");
        }

        UserAccount? user;
        try
        {
            user = await _users.FindByUserNameAsync(username.Trim(), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Token store failed");
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Token store unavailable");
        }

        if (user is null || !PasswordHasher.Verify(password, user.PasswordHash))
        {
            return UnauthorizedProblem("Invalid user name or password.");
        }

        return Ok(IssueTokens(user));
    }

    private TokenResponse IssueTokens(UserAccount user)
    {
        var access = _jwt.CreateAccessToken(user);
        var refresh = _refreshTokens.Issue(user.Id, user.UserName, TimeSpan.FromDays(Math.Max(1, _jwt.RefreshTokenDays)));
        return new TokenResponse
        {
            AccessToken = access,
            RefreshToken = refresh,
            ExpiresIn = Math.Max(1, _jwt.AccessTokenMinutes) * 60
        };
    }

    private UnauthorizedObjectResult UnauthorizedProblem(string detail) =>
        Unauthorized(new ProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized,
            Title = "Unauthorized",
            Detail = detail,
            Instance = HttpContext.Request.Path
        });
}

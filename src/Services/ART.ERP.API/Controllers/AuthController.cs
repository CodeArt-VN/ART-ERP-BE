using ART.ERP.API.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ART.ERP.API.Controllers;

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

    public sealed class LoginRequest
    {
        public string UserName { get; set; } = string.Empty;

        public string Password { get; set; } = string.Empty;
    }

    public sealed class RefreshRequest
    {
        public string RefreshToken { get; set; } = string.Empty;
    }

    public sealed class TokenResponse
    {
        public string AccessToken { get; set; } = string.Empty;

        public string RefreshToken { get; set; } = string.Empty;

        public string TokenType { get; set; } = "Bearer";

        public int ExpiresIn { get; set; }
    }

    /// <summary>Returns the active password policy.</summary>
    [HttpGet("password-policy")]
    [AllowAnonymous]
    public IActionResult GetPasswordPolicy() => Ok(_passwordPolicy.Options);

    /// <summary>Validates a candidate password against the policy.</summary>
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

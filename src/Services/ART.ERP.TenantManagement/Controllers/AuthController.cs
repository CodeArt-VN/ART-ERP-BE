using ART.ERP.TenantManagement.Auth;
using ART.ERP.TenantManagement.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ART.ERP.TenantManagement.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/v1/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly CatalogStore _store;
    private readonly ManageJwt _jwt;
    private readonly IRefreshTokenStore _refresh;

    public AuthController(CatalogStore store, ManageJwt jwt, IRefreshTokenStore refresh)
    {
        _store = store;
        _jwt = jwt;
        _refresh = refresh;
    }

    public sealed class TokenRequest
    {
        public string grant_type { get; set; } = string.Empty;
        public string? client_key { get; set; }
        public string? refresh_token { get; set; }
    }

    [HttpPost("token")]
    public IActionResult Token([FromBody] TokenRequest? body)
    {
        var grantType = body?.grant_type;
        var clientKey = body?.client_key;
        var refreshToken = body?.refresh_token;

        if (Request.HasFormContentType)
        {
            grantType = Request.Form["grant_type"].ToString();
            clientKey = Request.Form["client_key"].ToString();
            refreshToken = Request.Form["refresh_token"].ToString();
        }

        if (string.Equals(grantType, "client_key", StringComparison.OrdinalIgnoreCase))
        {
            return IssueFromClientKey(clientKey);
        }

        if (string.Equals(grantType, "refresh_token", StringComparison.OrdinalIgnoreCase))
        {
            return IssueFromRefresh(refreshToken);
        }

        return UnauthorizedProblem();
    }

    private IActionResult IssueFromClientKey(string? clientKey)
    {
        if (string.IsNullOrWhiteSpace(clientKey))
        {
            return UnauthorizedProblem();
        }

        var grant = _store.FindActiveKey(clientKey.Trim());
        if (grant == null || !_store.CanManage(grant))
        {
            return UnauthorizedProblem();
        }

        _store.TouchKey(grant.Id);
        return Ok(IssuePair(grant.TenantId, grant.Id));
    }

    private IActionResult IssueFromRefresh(string? refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken) || !_refresh.TryRedeem(refreshToken, out var record))
        {
            return UnauthorizedProblem();
        }

        var grant = _store.FindKeyById(record.ClientKeyId);
        if (grant == null || grant.TenantId != record.TenantId || !_store.CanManage(grant))
        {
            return UnauthorizedProblem();
        }

        _store.TouchKey(grant.Id);
        return Ok(IssuePair(grant.TenantId, grant.Id));
    }

    private object IssuePair(int tenantId, int clientKeyId)
    {
        var access = _jwt.CreateAccessToken(tenantId, clientKeyId);
        var refresh = _refresh.Issue(tenantId, clientKeyId, TimeSpan.FromDays(Math.Max(1, _jwt.RefreshTokenDays)));
        return new
        {
            access_token = access,
            refresh_token = refresh,
            expires_in = _jwt.AccessTokenMinutes * 60,
            token_type = "Bearer"
        };
    }

    private UnauthorizedObjectResult UnauthorizedProblem()
    {
        return Unauthorized(new ProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized,
            Title = "Unauthorized",
            Detail = "Invalid client key or refresh token."
        });
    }
}

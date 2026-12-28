using System.Text.Json;
using CA.TenantManagement.Auth;
using CA.TenantManagement.Data;
using Microsoft.AspNetCore.Mvc;

namespace CA.TenantManagement.Features.Auth;

/// <summary>Business rules for tenant management authentication.</summary>
public static partial class BS_Auth
{
    /// <summary>Issue access and refresh tokens via client key or refresh token grant.</summary>
    /// <param name="http">Current HTTP context carrying the JSON or form request.</param>
    /// <param name="store">Catalog store for client keys.</param>
    /// <param name="jwt">Access token issuer.</param>
    /// <param name="refresh">Refresh token store.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Token pair or an error result.</returns>
    /// <response code="200">Token pair issued.</response>
    /// <response code="400">Malformed request body.</response>
    /// <response code="401">Invalid client key or refresh token.</response>
    /// <response code="500">Server error.</response>
    public static async Task<IResult> IssueToken(HttpContext http, CatalogStore store, ManageJwt jwt, IRefreshTokenStore refresh, CancellationToken ct)
    {
        var request = http.Request;
        string? grantType;
        string? clientKey;
        string? refreshToken;

        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(ct);
            grantType = form["grant_type"].ToString();
            clientKey = form["client_key"].ToString();
            refreshToken = form["refresh_token"].ToString();
        }
        else
        {
            TokenRequest? body;
            try
            {
                using var reader = new StreamReader(request.Body);
                var json = await reader.ReadToEndAsync(ct);
                body = string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<TokenRequest>(json, JsonSerializerOptions.Web);
            }
            catch (JsonException)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest);
            }

            grantType = body?.grant_type;
            clientKey = body?.client_key;
            refreshToken = body?.refresh_token;
        }

        if (string.Equals(grantType, "client_key", StringComparison.OrdinalIgnoreCase))
        {
            return IssueFromClientKey(clientKey, store, jwt, refresh);
        }

        if (string.Equals(grantType, "refresh_token", StringComparison.OrdinalIgnoreCase))
        {
            return IssueFromRefresh(refreshToken, store, jwt, refresh);
        }

        return UnauthorizedProblem();
    }

    /// <summary>Issues a token pair from a client key.</summary>
    /// <param name="clientKey">Client key.</param>
    /// <param name="store">Catalog store for client keys.</param>
    /// <param name="jwt">Access token issuer.</param>
    /// <param name="refresh">Refresh token store.</param>
    /// <returns>Token pair or 401.</returns>
    private static IResult IssueFromClientKey(string? clientKey, CatalogStore store, ManageJwt jwt, IRefreshTokenStore refresh)
    {
        if (string.IsNullOrWhiteSpace(clientKey))
        {
            return UnauthorizedProblem();
        }

        var grant = store.FindActiveKey(clientKey.Trim());
        if (grant == null || !store.CanManage(grant))
        {
            return UnauthorizedProblem();
        }

        store.TouchKey(grant.Id);
        return Results.Ok(IssuePair(grant.TenantId, grant.Id, jwt, refresh));
    }

    /// <summary>Issues a token pair from a refresh token.</summary>
    /// <param name="refreshToken">Refresh token.</param>
    /// <param name="store">Catalog store for client keys.</param>
    /// <param name="jwt">Access token issuer.</param>
    /// <param name="refresh">Refresh token store.</param>
    /// <returns>Token pair or 401.</returns>
    private static IResult IssueFromRefresh(string? refreshToken, CatalogStore store, ManageJwt jwt, IRefreshTokenStore refresh)
    {
        if (string.IsNullOrWhiteSpace(refreshToken) || !refresh.TryRedeem(refreshToken, out var record))
        {
            return UnauthorizedProblem();
        }

        var grant = store.FindKeyById(record.ClientKeyId);
        if (grant == null || grant.TenantId != record.TenantId || !store.CanManage(grant))
        {
            return UnauthorizedProblem();
        }

        store.TouchKey(grant.Id);
        return Results.Ok(IssuePair(grant.TenantId, grant.Id, jwt, refresh));
    }

    /// <summary>Creates an access and refresh token pair.</summary>
    /// <param name="tenantId">Tenant id.</param>
    /// <param name="clientKeyId">Client key id.</param>
    /// <param name="jwt">Access token issuer.</param>
    /// <param name="refresh">Refresh token store.</param>
    /// <returns>Token pair.</returns>
    private static TokenResponse IssuePair(int tenantId, int clientKeyId, ManageJwt jwt, IRefreshTokenStore refresh)
    {
        var access = jwt.CreateAccessToken(tenantId, clientKeyId);
        var token = refresh.Issue(tenantId, clientKeyId, TimeSpan.FromDays(Math.Max(1, jwt.RefreshTokenDays)));
        return new TokenResponse(access, token, jwt.AccessTokenMinutes * 60, "Bearer");
    }

    /// <summary>Builds the 401 response for an invalid client key or refresh token.</summary>
    /// <returns>401 Unauthorized result.</returns>
    private static IResult UnauthorizedProblem()
    {
        return Results.Json(new ProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized,
            Title = "Unauthorized",
            Detail = "Invalid client key or refresh token."
        }, statusCode: StatusCodes.Status401Unauthorized);
    }
}

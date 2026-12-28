namespace CA.TenantManagement.Features.Auth;

/// <summary>Request payload for tenant authentication.</summary>
public sealed class TokenRequest
{
    /// <summary>Grant type: "client_key" or "refresh_token".</summary>
    public string grant_type { get; set; } = string.Empty;

    /// <summary>Client key (required for client_key grant).</summary>
    public string? client_key { get; set; }

    /// <summary>Refresh token (required for refresh_token grant).</summary>
    public string? refresh_token { get; set; }
}

/// <summary>Issued access and refresh token pair.</summary>
/// <param name="access_token">JWT access token.</param>
/// <param name="refresh_token">Refresh token.</param>
/// <param name="expires_in">Access token lifetime in seconds.</param>
/// <param name="token_type">Token type.</param>
public sealed record TokenResponse(string access_token, string refresh_token, int expires_in, string token_type);

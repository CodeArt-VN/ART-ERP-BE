namespace CA.TenantManagement.Features.Auth;

/// <summary>Authentication endpoint for tenant management client keys and refresh tokens.</summary>
public static class Auth_IssueToken
{
    /// <summary>Maps POST /api/v1/auth/token.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/auth/token", BS_Auth.IssueToken)
            .AllowAnonymous()
            .WithTags("Auth");
}

using CA.DAL;
using CA.Identity.Infrastructure;

namespace CA.Identity.Features.Auth;

/// <summary>Refresh token to exchange.</summary>
/// <param name="RefreshToken">Current refresh token.</param>
public sealed record RefreshTokenRequest(string RefreshToken)
{
    /// <summary>Describes the request without revealing the token.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => nameof(RefreshTokenRequest);
}

/// <summary>Rotates a refresh token while preserving the original authentication context.</summary>
public static class RefreshToken
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(RefreshTokenRequest request)
        => string.IsNullOrWhiteSpace(request.RefreshToken) || request.RefreshToken.Length > 128 ? "RefreshToken is invalid." : null;

    /// <summary>Registers the refresh endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Auth/RefreshToken", Handle)
            .AllowAnonymous()
            .WithTags("Auth")
            .WithSummary("Refresh tokens");

    /// <summary>Consumes a refresh token and issues a new token pair.</summary>
    /// <param name="request">Refresh token.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A new token pair.</returns>
    /// <response code="200">Tokens refreshed.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Invalid or expired refresh token.</response>
    private static async Task<IResult> Handle(RefreshTokenRequest request, AuthService auth, CancellationToken ct)
    {
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);

        var invalid = AuthResults.Error(StatusCodes.Status401Unauthorized, "invalid_refresh_token", "The refresh token is invalid or has expired.");
        var hash = AuthService.HashToken(request.RefreshToken);
        var ownerId = await auth.Db.ExecuteScalarAsync<string>(
            "SELECT UserId FROM dbo.tbl_ID_RefreshToken WHERE TenantId = @TenantId AND TokenHash = @Hash",
            new { auth.TenantId, Hash = hash }, ct);
        if (ownerId is null) return invalid;

        await using var tx = await auth.Db.BeginTransactionAsync(ct);

        // Lock the user before the token, in the same order as security stamp rotation.
        await auth.Db.ExecuteScalarAsync<string>(
            "SELECT Id FROM dbo.tbl_ID_User WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Id = @Id",
            new { auth.TenantId, Id = ownerId }, ct);

        var row = await auth.Db.QueryFirstOrDefaultAsync<RefreshRow>(
            """
            SELECT Id, UserId, SessionId, SecurityStamp, Amr, Acr, AuthTimeUtc, ExpiresAtUtc, ConsumedAtUtc, RevokedAtUtc
            FROM dbo.tbl_ID_RefreshToken WITH (UPDLOCK, HOLDLOCK)
            WHERE TenantId = @TenantId AND TokenHash = @Hash
            """,
            new { auth.TenantId, Hash = hash }, ct, role: DbRole.Primary);

        if (row is null || row.RevokedAtUtc is not null || AuthService.Utc(row.ExpiresAtUtc) <= auth.Now)
        {
            return invalid;
        }

        if (row.ConsumedAtUtc is not null)
        {
            // Reuse of a rotated token indicates theft, so the whole session is revoked.
            await auth.RevokeSessionAsync(row.SessionId, ct);
            await auth.AuditAsync(row.UserId, "RefreshToken", "Failure", ct, "ReuseDetected");
            await tx.CommitAsync(ct);
            return invalid;
        }

        var user = await auth.FindUserAsync(row.UserId, ct);
        if (user is not { IsActive: true } || user.IsLockedOut(auth.Now) || user.SecurityStamp != row.SecurityStamp)
        {
            await auth.RevokeSessionAsync(row.SessionId, ct);
            await tx.CommitAsync(ct);
            return invalid;
        }

        if (row.Acr == AuthLevels.SingleFactor
            && (user.RequiresMfa || (await auth.GetActiveFactorsAsync(user.Id, ct)).Count > 0))
        {
            await auth.RevokeSessionAsync(row.SessionId, ct);
            await tx.CommitAsync(ct);
            return invalid;
        }

        await auth.Db.ExecuteAsync(
            "UPDATE dbo.tbl_ID_RefreshToken SET ConsumedAtUtc = SYSUTCDATETIME() WHERE TenantId = @TenantId AND Id = @Id",
            new { auth.TenantId, row.Id }, ct);

        var context = new AuthContext(row.Amr.Split(' ', StringSplitOptions.RemoveEmptyEntries), row.Acr, AuthService.Utc(row.AuthTimeUtc), row.SessionId);
        var tokens = await auth.IssuePairAsync(user, context, AuthService.Utc(row.ExpiresAtUtc), ct);
        await tx.CommitAsync(ct);
        return AuthResults.Ok(auth.Http, tokens);
    }

    private sealed class RefreshRow
    {
        public Guid Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string SessionId { get; set; } = string.Empty;
        public string SecurityStamp { get; set; } = string.Empty;
        public string Amr { get; set; } = string.Empty;
        public string Acr { get; set; } = string.Empty;
        public DateTime AuthTimeUtc { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
        public DateTime? ConsumedAtUtc { get; set; }
        public DateTime? RevokedAtUtc { get; set; }
    }
}

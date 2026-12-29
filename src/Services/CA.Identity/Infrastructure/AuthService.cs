using System.Buffers.Text;
using System.Diagnostics;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CA.DAL;
using CA.Identity.Auth;
using CA.Identity.Contracts;

namespace CA.Identity.Infrastructure;

/// <summary>Row of <c>dbo.tbl_ID_User</c>.</summary>
internal sealed class AuthUser
{
    public string TenantId { get; set; } = string.Empty;
    public string Id { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public bool EmailConfirmed { get; set; }
    public string? PasswordHash { get; set; }
    public string SecurityStamp { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public bool IsSuperAdmin { get; set; }
    public bool MfaRequired { get; set; }
    public int AccessFailedCount { get; set; }
    public DateTime? LockoutEndAtUtc { get; set; }

    public bool RequiresMfa => MfaRequired || IsSuperAdmin;

    public bool IsLockedOut(DateTimeOffset now) => LockoutEndAtUtc is { } end && AuthService.Utc(end) > now;

    public IReadOnlyList<string> Roles { get; set; } = [];

    public TokenSubject Subject => new(TenantId, Id, UserName, SecurityStamp, Roles);
}

/// <summary>Row of <c>dbo.tbl_ID_MfaFactor</c>.</summary>
internal sealed class MfaFactor
{
    public Guid Id { get; set; }
    public string TenantId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string FactorType { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? DisplayName { get; set; }
    public byte[]? SecretCiphertext { get; set; }
    public int? KeyVersion { get; set; }
    public string? TotpAlgorithm { get; set; }
    public byte? TotpDigits { get; set; }
    public short? TotpPeriodSeconds { get; set; }
    public long? LastUsedTimeStep { get; set; }
    public byte[]? CredentialId { get; set; }
    public byte[]? CredentialIdHash { get; set; }
    public byte[]? PublicKey { get; set; }
    public int? CoseAlgorithm { get; set; }
    public long? SignCount { get; set; }
    public string? RpId { get; set; }
    public byte[]? UserHandle { get; set; }
    public string? Transports { get; set; }
    public bool? IsBackupEligible { get; set; }
    public string? PushProvider { get; set; }
    public string? PushDeviceId { get; set; }
    public byte[]? PushDeviceSecretHash { get; set; }
    public string? Destination { get; set; }
    public DateTime CreatedAtUtc { get; set; }

    public MfaFactorType Type => Enum.Parse<MfaFactorType>(FactorType);

    public EncryptedSecret Secret => new(SecretCiphertext!, KeyVersion!.Value);

    public string Binding => EnvelopeCrypto.Binding(TenantId, UserId, Id, FactorType);
}

/// <summary>Tokens issued after authentication completes.</summary>
/// <param name="AccessToken">JWT access token.</param>
/// <param name="ExpiresAt">Access token expiry.</param>
/// <param name="RefreshToken">Refresh token, absent for step-up tokens.</param>
/// <param name="RefreshTokenExpiresAt">Refresh token expiry.</param>
/// <param name="Acr">Assurance level.</param>
/// <param name="Amr">Authentication methods.</param>
/// <param name="AuthTime">Authentication time.</param>
/// <param name="TrustedDeviceToken">Trusted device token when the device was remembered.</param>
/// <param name="TokenType">Authorization scheme.</param>
public sealed record TokenResponse(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    string? RefreshToken,
    DateTimeOffset? RefreshTokenExpiresAt,
    string Acr,
    IReadOnlyList<string> Amr,
    DateTimeOffset AuthTime,
    string? TrustedDeviceToken = null,
    string TokenType = "Bearer")
{
    /// <summary>Describes the response without revealing tokens.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"TokenResponse {{ Acr = {Acr}, ExpiresAt = {ExpiresAt:O} }}";
}

/// <summary>Caller allowed to change MFA settings.</summary>
internal sealed record EnrollmentCaller(AuthUser User, AuthContext? Session, MfaChallenge? Enrollment);

/// <summary>Shared user, session, audit, and outbox operations for the Identity features.</summary>
internal sealed class AuthService
{
    private const string UserColumns = """
        TenantId, Id, UserName, Email, EmailConfirmed, PasswordHash, SecurityStamp,
        IsActive, IsSuperAdmin, MfaRequired, AccessFailedCount, LockoutEndAtUtc
        """;

    private const string FactorColumns = """
        Id, TenantId, UserId, FactorType, Status, DisplayName, SecretCiphertext, KeyVersion,
        TotpAlgorithm, TotpDigits, TotpPeriodSeconds, LastUsedTimeStep,
        CredentialId, CredentialIdHash, PublicKey, CoseAlgorithm, SignCount, RpId, UserHandle, Transports, IsBackupEligible,
        PushProvider, PushDeviceId, PushDeviceSecretHash, Destination, CreatedAtUtc
        """;

    private readonly IHttpContextAccessor _http;
    private readonly IConfiguration _configuration;

    public AuthService(
        IDataAccess db,
        ITenantContext tenant,
        IMfaChallengeStore challenges,
        JwtTokenIssuer issuer,
        TimeProvider time,
        IHttpContextAccessor http,
        IConfiguration configuration)
    {
        Db = db;
        TenantId = tenant.TenantId.Trim();
        Challenges = challenges;
        Issuer = issuer;
        Time = time;
        _http = http;
        _configuration = configuration;
    }

    public IDataAccess Db { get; }
    public string TenantId { get; }
    public IMfaChallengeStore Challenges { get; }
    public JwtTokenIssuer Issuer { get; }
    public TimeProvider Time { get; }
    public DateTimeOffset Now => Time.GetUtcNow();
    public HttpContext Http => _http.HttpContext ?? throw new InvalidOperationException("No active HTTP request.");

    public TimeSpan ChallengeLifetime => TimeSpan.FromSeconds(Math.Clamp(_configuration.GetValue("Mfa:Challenge:LifetimeSeconds", 300), 60, 600));
    public TimeSpan PreAuthLifetime => TimeSpan.FromSeconds(Math.Clamp(_configuration.GetValue("Mfa:Challenge:PreAuthLifetimeSeconds", 600), 120, 900));
    public int MaxAttempts => Math.Clamp(_configuration.GetValue("Mfa:Challenge:MaxAttempts", 5), 1, 10);
    public TimeSpan StepUpMaxAge => TimeSpan.FromSeconds(Math.Clamp(_configuration.GetValue("Mfa:StepUp:MaxAgeSeconds", 300), 60, 900));

    public static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    public static string? UserIdOf(ClaimsPrincipal principal)
        => principal.Identity?.IsAuthenticated == true
            ? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? principal.FindFirst("sub")?.Value
            : null;

    public string? ClientIp => Truncate(Http.Connection.RemoteIpAddress?.ToString(), 64);

    public string? UserAgent => Truncate(Http.Request.Headers.UserAgent.ToString(), 512);

    public static string? Truncate(string? value, int max)
        => string.IsNullOrEmpty(value) ? null : value.Length <= max ? value : value[..max];

    public Task<IReadOnlyList<string>> LoadRoleCodesAsync(string userId, CancellationToken ct)
        => Db.QueryAsync<string>(
            """
            SELECT r.Code
            FROM dbo.tbl_ID_UserRole ur
            INNER JOIN dbo.tbl_ID_Role r ON r.TenantId = ur.TenantId AND r.Id = ur.RoleId AND r.IsDeleted = 0
            WHERE ur.TenantId = @TenantId AND ur.UserId = @UserId AND ur.IsDeleted = 0
            """,
            new { TenantId, UserId = userId }, ct, role: DbRole.ReadOnly);

    public Task<AuthUser?> FindUserAsync(string userId, CancellationToken ct)
        => Db.QueryFirstOrDefaultAsync<AuthUser>(
            $"SELECT {UserColumns} FROM dbo.tbl_ID_User WHERE TenantId = @TenantId AND Id = @Id AND IsDeleted = 0",
            new { TenantId, Id = userId }, ct, role: DbRole.Primary);

    public async Task<AuthUser?> FindUserByNameAsync(string userName, CancellationToken ct)
    {
        var normalized = userName.Trim().ToUpperInvariant();
        var user = await Db.QueryFirstOrDefaultAsync<AuthUser>(
            $"SELECT {UserColumns} FROM dbo.tbl_ID_User WHERE TenantId = @TenantId AND NormalizedUserName = @Normalized AND IsDeleted = 0",
            new { TenantId, Normalized = normalized }, ct, role: DbRole.Primary);

        if (!_configuration.GetValue("Mfa:LegacyUsers:Enabled", true))
        {
            return user;
        }

        var legacy = await Db.QueryFirstOrDefaultAsync<UserAccount>(
            """
            IF OBJECT_ID(N'dbo.AspNetUsers', N'U') IS NOT NULL
                EXEC sp_executesql N'SELECT TOP (1) CAST(Id AS nvarchar(128)) AS Id, UserName, PasswordHash FROM dbo.AspNetUsers WHERE UserName = @UserName',
                    N'@UserName nvarchar(256)', @UserName = @UserName;
            """,
            new { UserName = userName.Trim() }, ct, role: DbRole.Primary);
        if (legacy is null || string.IsNullOrEmpty(legacy.Id))
        {
            return user;
        }

        if (user is null)
        {
            await Db.ExecuteAsync(
                """
                INSERT INTO dbo.tbl_ID_User (TenantId, Id, UserName, NormalizedUserName, PasswordHash)
                SELECT @TenantId, @Id, @UserName, @Normalized, @PasswordHash
                WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.tbl_ID_User WITH (UPDLOCK, HOLDLOCK)
                    WHERE TenantId = @TenantId AND (Id = @Id OR NormalizedUserName = @Normalized));
                """,
                new { TenantId, legacy.Id, legacy.UserName, Normalized = normalized, legacy.PasswordHash }, ct);
            user = await FindUserAsync(legacy.Id, ct);
        }

        if (user is not null && user.Id == legacy.Id && !string.Equals(user.PasswordHash, legacy.PasswordHash, StringComparison.Ordinal))
        {
            // A password change in the legacy store invalidates sessions issued here.
            await using var tx = await Db.BeginTransactionAsync(ct);
            await Db.ExecuteAsync(
                "UPDATE dbo.tbl_ID_User SET PasswordHash = @PasswordHash, UpdatedAtUtc = SYSUTCDATETIME() WHERE TenantId = @TenantId AND Id = @Id",
                new { TenantId, user.Id, legacy.PasswordHash }, ct);
            await RotateSecurityStampAsync(user, "LegacyPasswordChanged", ct);
            await tx.CommitAsync(ct);
            user.PasswordHash = legacy.PasswordHash;
        }

        return user;
    }

    public Task<IReadOnlyList<MfaFactor>> GetActiveFactorsAsync(string userId, CancellationToken ct)
        => Db.QueryAsync<MfaFactor>(
            $"SELECT {FactorColumns} FROM dbo.tbl_ID_MfaFactor WHERE TenantId = @TenantId AND UserId = @UserId AND Status = 'Active' ORDER BY CreatedAtUtc",
            new { TenantId, UserId = userId }, ct, role: DbRole.Primary);

    public Task<MfaFactor?> GetFactorAsync(string userId, Guid factorId, string status, CancellationToken ct)
        => Db.QueryFirstOrDefaultAsync<MfaFactor>(
            $"SELECT {FactorColumns} FROM dbo.tbl_ID_MfaFactor WHERE TenantId = @TenantId AND UserId = @UserId AND Id = @Id AND Status = @Status",
            new { TenantId, UserId = userId, Id = factorId, Status = status }, ct, role: DbRole.Primary);

    public async Task RecordFailureAsync(AuthUser user, CancellationToken ct)
    {
        var maxFailures = Math.Clamp(_configuration.GetValue("Mfa:Lockout:MaxFailures", 10), 3, 50);
        var minutes = Math.Clamp(_configuration.GetValue("Mfa:Lockout:Minutes", 15), 1, 1440);
        await Db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_User
            SET LockoutEndAtUtc = CASE WHEN AccessFailedCount + 1 >= @MaxFailures THEN DATEADD(minute, @Minutes, SYSUTCDATETIME()) ELSE LockoutEndAtUtc END,
                AccessFailedCount = CASE WHEN AccessFailedCount + 1 >= @MaxFailures THEN 0 ELSE AccessFailedCount + 1 END,
                UpdatedAtUtc = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND Id = @Id
            """,
            new { TenantId, user.Id, MaxFailures = maxFailures, Minutes = minutes }, ct);
    }

    public Task AuditAsync(
        string? userId,
        string eventType,
        string outcome,
        CancellationToken ct,
        string? reason = null,
        MfaFactorType? factorType = null,
        Guid? factorId = null,
        string? challengeRef = null)
        => Db.ExecuteAsync(
            """
            INSERT INTO dbo.tbl_ID_AuditLog (TenantId, UserId, FactorId, FactorType, ChallengeRef, EventType, Outcome, Reason, IpAddress, UserAgent, TraceId)
            VALUES (@TenantId, @UserId, @FactorId, @FactorType, @ChallengeRef, @EventType, @Outcome, @Reason, @IpAddress, @UserAgent, @TraceId)
            """,
            new
            {
                TenantId,
                UserId = userId,
                FactorId = factorId,
                FactorType = factorType?.ToString(),
                ChallengeRef = challengeRef,
                EventType = eventType,
                Outcome = outcome,
                Reason = Truncate(reason, 256),
                IpAddress = ClientIp,
                UserAgent,
                TraceId = Truncate(Activity.Current?.TraceId.ToString() ?? Http.TraceIdentifier, 64)
            }, ct);

    public Task OutboxAsync<T>(string type, T payload, CancellationToken ct)
        => Db.ExecuteAsync(
            "INSERT INTO dbo.tbl_ID_OutboxEvent (Id, TenantId, EventType, PayloadJson, OccurredAt, RetryCount) VALUES (@Id, @TenantId, @Type, @Payload, SYSUTCDATETIME(), 0)",
            new { Id = Guid.NewGuid(), TenantId, Type = type, Payload = JsonSerializer.Serialize(payload) }, ct);

    /// <summary>Locks the user row inside the current transaction and checks the stamp.</summary>
    public async Task<bool> LockUserAsync(AuthUser user, CancellationToken ct)
    {
        var stamp = await Db.ExecuteScalarAsync<string>(
            "SELECT SecurityStamp FROM dbo.tbl_ID_User WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = @TenantId AND Id = @Id AND IsActive = 1",
            new { TenantId, user.Id }, ct);
        return string.Equals(stamp, user.SecurityStamp, StringComparison.Ordinal);
    }

    /// <summary>Changes the security stamp and revokes sessions. Call inside a transaction.</summary>
    public async Task RotateSecurityStampAsync(AuthUser user, string reason, CancellationToken ct)
    {
        var stamp = Guid.NewGuid().ToString("N");
        await Db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_User SET SecurityStamp = @Stamp, UpdatedAtUtc = SYSUTCDATETIME() WHERE TenantId = @TenantId AND Id = @Id;
            UPDATE dbo.tbl_ID_RefreshToken SET RevokedAtUtc = SYSUTCDATETIME() WHERE TenantId = @TenantId AND UserId = @Id AND RevokedAtUtc IS NULL;
            UPDATE dbo.tbl_ID_TrustedDevice SET RevokedAtUtc = SYSUTCDATETIME() WHERE TenantId = @TenantId AND UserId = @Id AND RevokedAtUtc IS NULL;
            """,
            new { TenantId, user.Id, Stamp = stamp }, ct);
        await OutboxAsync(SecurityStampChanged.EventType, new SecurityStampChanged(TenantId, user.Id, stamp, reason, Now.UtcDateTime), ct);
        user.SecurityStamp = stamp;
    }

    public async Task<TokenResponse> StartSessionAsync(AuthUser user, IReadOnlyList<string> methods, string acr, CancellationToken ct)
    {
        var now = Now;
        var context = new AuthContext(methods, acr, DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds()), Guid.NewGuid().ToString("N"));
        await using var tx = await Db.BeginTransactionAsync(ct);
        if (!await LockUserAsync(user, ct))
        {
            throw new SessionConflictException();
        }

        await Db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_User SET AccessFailedCount = 0, LockoutEndAtUtc = NULL, LastLoginAtUtc = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND Id = @Id;
            DELETE FROM dbo.tbl_ID_RefreshToken WHERE TenantId = @TenantId AND UserId = @Id AND ExpiresAtUtc < SYSUTCDATETIME();
            """,
            new { TenantId, user.Id }, ct);
        var tokens = await IssuePairAsync(user, context, now.Add(Issuer.RefreshTokenLifetime), ct);
        await tx.CommitAsync(ct);
        return tokens;
    }

    public async Task<TokenResponse> IssuePairAsync(AuthUser user, AuthContext context, DateTimeOffset refreshExpiresAt, CancellationToken ct)
    {
        user.Roles = await LoadRoleCodesAsync(user.Id, ct);
        var access = Issuer.Issue(user.Subject, context);
        var refresh = NewToken();
        await Db.ExecuteAsync(
            """
            INSERT INTO dbo.tbl_ID_RefreshToken (TenantId, UserId, SessionId, TokenHash, SecurityStamp, Amr, Acr, AuthTimeUtc, ExpiresAtUtc)
            VALUES (@TenantId, @UserId, @SessionId, @TokenHash, @SecurityStamp, @Amr, @Acr, @AuthTimeUtc, @ExpiresAtUtc)
            """,
            new
            {
                TenantId,
                UserId = user.Id,
                context.SessionId,
                TokenHash = HashToken(refresh),
                user.SecurityStamp,
                Amr = string.Join(' ', context.Methods),
                context.Acr,
                AuthTimeUtc = context.AuthTime.UtcDateTime,
                ExpiresAtUtc = refreshExpiresAt.UtcDateTime
            }, ct);
        return new TokenResponse(access.Token, access.ExpiresAt, refresh, refreshExpiresAt, context.Acr, context.Methods, context.AuthTime);
    }

    public Task RevokeSessionAsync(string sessionId, CancellationToken ct)
        => Db.ExecuteAsync(
            "UPDATE dbo.tbl_ID_RefreshToken SET RevokedAtUtc = SYSUTCDATETIME() WHERE TenantId = @TenantId AND SessionId = @SessionId AND RevokedAtUtc IS NULL",
            new { TenantId, SessionId = sessionId }, ct);

    public async Task<bool> IsSessionValidAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        var userId = UserIdOf(principal);
        var context = JwtTokenIssuer.ReadContext(principal);
        var stamp = principal.FindFirst(JwtTokenIssuer.SecurityStampClaim)?.Value;
        if (userId is null || context is null || stamp is null)
        {
            return false;
        }

        var found = await Db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1)
            FROM dbo.tbl_ID_User u
            WHERE u.TenantId = @TenantId AND u.Id = @UserId AND u.IsActive = 1 AND u.SecurityStamp = @Stamp
              AND EXISTS (
                SELECT 1 FROM dbo.tbl_ID_RefreshToken r
                WHERE r.TenantId = @TenantId AND r.SessionId = @SessionId AND r.UserId = @UserId
                  AND r.RevokedAtUtc IS NULL AND r.ConsumedAtUtc IS NULL AND r.ExpiresAtUtc > SYSUTCDATETIME())
            """,
            new { TenantId, UserId = userId, Stamp = stamp, context.SessionId }, ct);
        return found == 1;
    }

    /// <summary>Loads the user of a challenge when the account is still usable and unchanged.</summary>
    public async Task<AuthUser?> LoadChallengeUserAsync(MfaChallenge challenge, CancellationToken ct)
    {
        var user = await FindUserAsync(challenge.UserId, ct);
        return user is { IsActive: true } && !user.IsLockedOut(Now) && user.SecurityStamp == challenge.SecurityStamp ? user : null;
    }

    public async Task<(AuthUser User, AuthContext Context)?> CurrentAsync(CancellationToken ct)
    {
        var principal = Http.User;
        var userId = UserIdOf(principal);
        var context = JwtTokenIssuer.ReadContext(principal);
        if (userId is null || context is null)
        {
            return null;
        }

        var user = await FindUserAsync(userId, ct);
        return user is { IsActive: true } && !user.IsLockedOut(Now) ? (user, context) : null;
    }

    /// <summary>
    /// Resolves who may change MFA settings. Users who already have MFA need a fresh step-up;
    /// users without MFA need a recent sign-in or an enrollment-only pre-auth session.
    /// </summary>
    public async Task<(EnrollmentCaller? Caller, IResult? Error)> ResolveEnrollmentCallerAsync(string? enrollmentToken, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(enrollmentToken))
        {
            var challenge = await Challenges.GetAsync(TenantId, enrollmentToken, ct);
            if (challenge is not { Purpose: MfaChallengePurpose.PreAuth, EnrollmentRequired: true })
            {
                return (null, AuthResults.InvalidChallenge());
            }

            var owner = await LoadChallengeUserAsync(challenge, ct);
            if (owner is null || (await GetActiveFactorsAsync(owner.Id, ct)).Count > 0)
            {
                return (null, AuthResults.InvalidChallenge());
            }

            return (new EnrollmentCaller(owner, null, challenge), null);
        }

        if (await CurrentAsync(ct) is not { } current)
        {
            return (null, AuthResults.Unauthorized());
        }

        var hasMfa = (await GetActiveFactorsAsync(current.User.Id, ct)).Count > 0;
        var required = hasMfa ? AuthLevels.StepUp : AuthLevels.SingleFactor;
        if (!Issuer.Satisfies(Http.User, required, StepUpMaxAge))
        {
            return (null, hasMfa ? AuthResults.StepUpRequired() : AuthResults.ReauthenticationRequired());
        }

        return (new EnrollmentCaller(current.User, current.Context, null), null);
    }

    /// <summary>Records an enrollment inside the current transaction.</summary>
    public async Task RecordEnrollmentAsync(AuthUser user, Guid factorId, MfaFactorType type, CancellationToken ct)
    {
        await OutboxAsync(MfaEnrolled.EventType, new MfaEnrolled(TenantId, user.Id, factorId, type.ToString(), Now.UtcDateTime), ct);
        await RotateSecurityStampAsync(user, "MfaEnrolled", ct);
        await AuditAsync(user.Id, "MfaEnrolled", "Success", ct, factorType: type, factorId: factorId);
    }

    /// <summary>Issues a replacement session after the security stamp changed.</summary>
    public async Task<IResult> CompleteEnrollmentAsync(EnrollmentCaller caller, MfaFactorType type, object data, CancellationToken ct)
    {
        IReadOnlyList<string> methods;
        if (caller.Enrollment is { } enrollment)
        {
            if (await Challenges.TryConsumeAsync(TenantId, enrollment.Id, ct) is null)
            {
                return AuthResults.InvalidChallenge();
            }

            methods = enrollment.CompletedMethods;
        }
        else
        {
            methods = caller.Session!.Methods;
        }

        var tokens = await StartSessionAsync(caller.User, WithFactor(methods, type), AuthLevels.MultiFactor, ct);
        return AuthResults.Ok(Http, new { factor = data, tokens });
    }

    public static IReadOnlyList<string> WithFactor(IEnumerable<string> methods, MfaFactorType type, params string[] extra)
        => methods.Append(AuthMethods.For(type)).Concat(extra).Append(AuthMethods.MultiFactor).Distinct(StringComparer.Ordinal).ToArray();

    public async Task<string?> RememberDeviceAsync(AuthUser user, string? deviceName, CancellationToken ct)
    {
        var days = Math.Clamp(_configuration.GetValue("Mfa:TrustedDevice:Days", 30), 0, 90);
        if (days == 0 || user.IsSuperAdmin)
        {
            return null;
        }

        var token = NewToken();
        await Db.ExecuteAsync(
            """
            INSERT INTO dbo.tbl_ID_TrustedDevice (TenantId, UserId, DeviceTokenHash, DeviceName, UserAgent, IpAddress, SecurityStamp, ExpiresAtUtc)
            VALUES (@TenantId, @UserId, @Hash, @DeviceName, @UserAgent, @IpAddress, @SecurityStamp, DATEADD(day, @Days, SYSUTCDATETIME()))
            """,
            new
            {
                TenantId,
                UserId = user.Id,
                Hash = HashToken(token),
                DeviceName = Truncate(deviceName?.Trim(), 128),
                UserAgent,
                IpAddress = ClientIp,
                user.SecurityStamp,
                Days = days
            }, ct);
        await AuditAsync(user.Id, "TrustedDeviceAdded", "Success", ct);
        return token;
    }

    public async Task<bool> UseTrustedDeviceAsync(AuthUser user, string? token, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(token) || user.IsSuperAdmin || _configuration.GetValue("Mfa:TrustedDevice:Days", 30) <= 0)
        {
            return false;
        }

        var updated = await Db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_TrustedDevice SET LastUsedAtUtc = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND UserId = @UserId AND DeviceTokenHash = @Hash AND SecurityStamp = @SecurityStamp
              AND RevokedAtUtc IS NULL AND ExpiresAtUtc > SYSUTCDATETIME()
            """,
            new { TenantId, UserId = user.Id, Hash = HashToken(token), user.SecurityStamp }, ct);
        return updated == 1;
    }
}

/// <summary>Raised when the account changed while a session was being created.</summary>
internal sealed class SessionConflictException : Exception
{
    public SessionConflictException() : base("The account changed during sign-in.")
    {
    }
}

/// <summary>Standard responses of the Identity endpoints.</summary>
internal static class AuthResults
{
    public static IResult Ok(HttpContext http, object value)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.Pragma = "no-cache";
        return Results.Ok(value);
    }

    public static IResult Error(int status, string code, string detail)
        => Results.Problem(statusCode: status, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });

    public static IResult BadRequest(string detail) => Error(StatusCodes.Status400BadRequest, "invalid_request", detail);
    public static IResult Unauthorized() => Error(StatusCodes.Status401Unauthorized, "unauthorized", "Authentication is required.");
    public static IResult InvalidCredentials() => Error(StatusCodes.Status401Unauthorized, "invalid_credentials", "Invalid user name or password.");
    public static IResult InvalidChallenge() => Error(StatusCodes.Status401Unauthorized, "invalid_challenge", "The challenge is invalid or has expired.");
    public static IResult InvalidCode() => Error(StatusCodes.Status401Unauthorized, "invalid_code", "Verification failed.");
    public static IResult Conflict(string detail) => Error(StatusCodes.Status409Conflict, "conflict", detail);
    public static IResult Unavailable(string detail) => Error(StatusCodes.Status503ServiceUnavailable, "mfa_unavailable", detail);
    public static IResult StepUpRequired() => Error(StatusCodes.Status403Forbidden, "step_up_required", "Step-up authentication is required.");
    public static IResult ReauthenticationRequired() => Error(StatusCodes.Status403Forbidden, "reauthentication_required", "Sign in again to continue.");
}

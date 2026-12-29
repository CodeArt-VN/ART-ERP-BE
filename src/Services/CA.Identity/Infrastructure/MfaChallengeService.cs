using System.Security.Cryptography;
using System.Text;

namespace CA.Identity.Infrastructure;

/// <summary>Factor offered to the client.</summary>
/// <param name="Id">Factor identifier, absent for recovery codes.</param>
/// <param name="Type">Factor type.</param>
/// <param name="DisplayName">Display name.</param>
/// <param name="Hint">Masked destination, if any.</param>
public sealed record FactorOption(Guid? Id, string Type, string? DisplayName, string? Hint);

/// <summary>WebAuthn assertion returned by the browser. Binary fields are Base64Url.</summary>
/// <param name="CredentialId">Credential identifier.</param>
/// <param name="ClientDataJson">Client data JSON.</param>
/// <param name="AuthenticatorData">Authenticator data.</param>
/// <param name="Signature">Assertion signature.</param>
/// <param name="UserHandle">Optional user handle.</param>
public sealed record WebAuthnAssertion(
    string CredentialId,
    string ClientDataJson,
    string AuthenticatorData,
    string Signature,
    string? UserHandle = null);

/// <summary>Creates, verifies, and completes MFA challenges.</summary>
internal sealed class MfaChallengeService
{
    private const int MaxChallengesPerSession = 5;

    private readonly AuthService _auth;
    private readonly EnvelopeCrypto _crypto;
    private readonly OtpService _otp;
    private readonly WebAuthnHelper _webAuthn;
    private readonly RecoveryCodeService _recovery;
    private readonly Dictionary<PushProvider, IPushSender> _push;
    private readonly IConfiguration _configuration;
    private readonly ILogger<MfaChallengeService> _logger;

    public MfaChallengeService(
        AuthService auth,
        EnvelopeCrypto crypto,
        OtpService otp,
        WebAuthnHelper webAuthn,
        RecoveryCodeService recovery,
        IEnumerable<IPushSender> pushSenders,
        IConfiguration configuration,
        ILogger<MfaChallengeService> logger)
    {
        _auth = auth;
        _crypto = crypto;
        _otp = otp;
        _webAuthn = webAuthn;
        _recovery = recovery;
        _push = pushSenders.ToDictionary(s => s.Provider);
        _configuration = configuration;
        _logger = logger;
    }

    public static bool TryParseFactor(string? value, out MfaFactorType type)
    {
        type = default;
        return !string.IsNullOrWhiteSpace(value)
            && !char.IsDigit(value.Trim()[0])
            && Enum.TryParse(value.Trim(), ignoreCase: true, out type)
            && Enum.IsDefined(type);
    }

    public bool IsPushAvailable(PushProvider provider) => _push.ContainsKey(provider);

    public bool IsUsable(MfaFactor factor) => factor.Type switch
    {
        MfaFactorType.Totp => true,
        MfaFactorType.EmailOtp => _otp.IsAvailable,
        MfaFactorType.WebAuthn => _webAuthn.GetRelyingParty(_auth.TenantId)?.RpId == factor.RpId,
        MfaFactorType.Push => Enum.TryParse<PushProvider>(factor.PushProvider, out var p) && _push.ContainsKey(p),
        _ => false
    };

    public async Task<IReadOnlyList<FactorOption>> OptionsAsync(AuthUser user, IReadOnlyList<MfaFactor> factors, CancellationToken ct)
    {
        var options = factors.Where(IsUsable)
            .Select(f => new FactorOption(f.Id, f.FactorType, f.DisplayName, f.Type == MfaFactorType.EmailOtp ? MaskEmail(f.Destination) : null))
            .ToList();
        if (factors.Count > 0 && await _recovery.CountAvailableAsync(user.Id, ct) > 0)
        {
            options.Add(new FactorOption(null, nameof(MfaFactorType.RecoveryCode), "Recovery code", null));
        }

        return options;
    }

    public static string? MaskEmail(string? email)
    {
        var at = email?.IndexOf('@') ?? -1;
        return at <= 0 ? null : $"{email![0]}***{email[at..]}";
    }

    public string? Origin(string? requested)
        => string.IsNullOrWhiteSpace(requested) ? _auth.Http.Request.Headers.Origin.ToString() : requested;

    /// <summary>Reserves one challenge creation on a pre-auth session.</summary>
    public async Task<MfaChallenge?> ReserveCreationAsync(MfaChallenge parent, CancellationToken ct)
    {
        for (var i = 0; i < 3; i++)
        {
            if (parent.ChallengesCreated >= MaxChallengesPerSession)
            {
                return null;
            }

            var updated = await _auth.Challenges.TryUpdateAsync(parent with { ChallengesCreated = parent.ChallengesCreated + 1 }, ct);
            if (updated is not null)
            {
                return updated;
            }

            if (await _auth.Challenges.GetAsync(_auth.TenantId, parent.Id, ct) is not { } fresh)
            {
                return null;
            }

            parent = fresh;
        }

        return null;
    }

    public async Task<IResult> CreateAsync(
        AuthUser user,
        MfaFactorType type,
        Guid? factorId,
        string? origin,
        MfaChallenge? parent,
        AuthContext? session,
        CancellationToken ct)
    {
        var factors = await _auth.GetActiveFactorsAsync(user.Id, ct);
        MfaFactor? factor = null;
        if (type == MfaFactorType.RecoveryCode)
        {
            if (factors.Count == 0 || await _recovery.CountAvailableAsync(user.Id, ct) == 0)
            {
                return AuthResults.BadRequest("No recovery codes are available.");
            }
        }
        else
        {
            factor = factors.FirstOrDefault(f => f.Type == type && (factorId is null || f.Id == factorId) && IsUsable(f));
            if (factor is null)
            {
                return factors.Any(f => f.Type == type && (factorId is null || f.Id == factorId))
                    ? AuthResults.Unavailable("This MFA method is currently unavailable.")
                    : AuthResults.BadRequest("The selected MFA method is not enrolled.");
            }
        }

        WebAuthnCeremony? ceremony = null;
        if (type == MfaFactorType.WebAuthn)
        {
            ceremony = _webAuthn.Begin(_auth.TenantId, Origin(origin));
            if (ceremony is null)
            {
                return AuthResults.Error(StatusCodes.Status403Forbidden, "origin_not_allowed", "This origin is not allowed for passkeys.");
            }
        }

        if (type is MfaFactorType.EmailOtp or MfaFactorType.Push && await DeliveryThrottledAsync(user.Id, ct))
        {
            return AuthResults.Error(StatusCodes.Status429TooManyRequests, "too_many_requests", "Too many verification requests. Try again later.");
        }

        var now = _auth.Now;
        var lifetime = type == MfaFactorType.EmailOtp ? _otp.Lifetime : _auth.ChallengeLifetime;
        var expires = now.Add(lifetime);
        if (parent is not null && parent.ExpiresAt < expires)
        {
            expires = parent.ExpiresAt;
        }

        var id = MfaChallenge.NewId();
        var challenge = new MfaChallenge
        {
            Id = id,
            TenantId = _auth.TenantId,
            UserId = user.Id,
            Purpose = parent is null ? MfaChallengePurpose.StepUp : MfaChallengePurpose.Login,
            SecurityStamp = user.SecurityStamp,
            CreatedAt = now,
            ExpiresAt = expires,
            FactorType = type,
            // Any passkey of the user may answer unless one was chosen explicitly.
            FactorId = type == MfaFactorType.WebAuthn ? factorId : factor?.Id,
            ParentId = parent?.Id,
            CompletedMethods = parent?.CompletedMethods ?? session!.Methods,
            SessionId = session?.SessionId,
            RequiredAcr = session is null ? null : AuthLevels.StepUp,
            MaxAttempts = type == MfaFactorType.EmailOtp ? _otp.MaxAttempts : _auth.MaxAttempts,
            WebAuthn = ceremony
        };

        string? code = null;
        if (type == MfaFactorType.EmailOtp)
        {
            var generated = _otp.Generate(id);
            code = generated.Code;
            challenge = challenge with { Otp = generated.Hash };
        }
        else if (type == MfaFactorType.Push)
        {
            var digits = _configuration.GetValue("Mfa:Push:MatchingDigits", 2) == 3 ? 3 : 2;
            challenge = challenge with { Push = PushChallenge.Create(id, digits) };
        }

        await _auth.Challenges.CreateAsync(challenge, ct);
        try
        {
            if (code is not null)
            {
                await _otp.SendAsync(new OtpMessage(_auth.TenantId, user.Id, OtpChannel.Email, factor!.Destination!, code, expires, challenge.Ref), ct);
            }
            else if (challenge.Push is { } push)
            {
                await SendPushAsync(factor!, push, expires, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            await _auth.Challenges.RemoveAsync(_auth.TenantId, id, CancellationToken.None);
            _logger.LogWarning("MFA delivery failed for {FactorType} challenge {ChallengeRef}: {ErrorType}", type, challenge.Ref, ex.GetType().Name);
            await _auth.AuditAsync(user.Id, "ChallengeCreated", "Failure", ct, "DeliveryFailed", type, factor?.Id, challenge.Ref);
            return AuthResults.Unavailable("The verification request could not be delivered.");
        }

        await _auth.AuditAsync(user.Id, session is null ? "ChallengeCreated" : "StepUpStarted", "Info", ct,
            factorType: type, factorId: factor?.Id, challengeRef: challenge.Ref);

        object? webAuthn = null;
        if (ceremony is not null)
        {
            webAuthn = new
            {
                challenge = WebAuthnHelper.Encode(ceremony.Challenge),
                rpId = ceremony.RpId,
                timeout = (int)lifetime.TotalMilliseconds,
                userVerification = _webAuthn.RequireUserVerification ? "required" : "preferred",
                allowCredentials = factors
                    .Where(f => f.Type == MfaFactorType.WebAuthn && f.RpId == ceremony.RpId && (factorId is null || f.Id == factorId))
                    .Select(Descriptor)
                    .ToArray()
            };
        }

        return AuthResults.Ok(_auth.Http, new
        {
            challengeId = id,
            factorType = type.ToString(),
            expiresAt = expires,
            hint = type == MfaFactorType.EmailOtp ? MaskEmail(factor!.Destination) : null,
            matchingNumber = challenge.Push?.MatchingNumber,
            webAuthn
        });
    }

    public static object Descriptor(MfaFactor factor) => new
    {
        type = "public-key",
        id = WebAuthnHelper.Encode(factor.CredentialId!),
        transports = string.IsNullOrEmpty(factor.Transports) ? [] : factor.Transports.Split(',')
    };

    public async Task<bool> DeliveryThrottledAsync(string userId, CancellationToken ct)
    {
        var limit = Math.Clamp(_configuration.GetValue("Mfa:Challenge:MaxDeliveriesPer15Minutes", 10), 1, 100);
        var count = await _auth.Db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1) FROM dbo.tbl_ID_AuditLog
            WHERE TenantId = @TenantId AND UserId = @UserId AND OccurredAtUtc > DATEADD(minute, -15, SYSUTCDATETIME())
              AND EventType IN ('ChallengeCreated', 'StepUpStarted', 'EnrollmentStarted')
              AND FactorType IN ('EmailOtp', 'Push')
            """,
            new { _auth.TenantId, UserId = userId }, ct);
        return count >= limit;
    }

    private async Task SendPushAsync(MfaFactor factor, PushChallenge push, DateTimeOffset expires, CancellationToken ct)
    {
        var provider = Enum.Parse<PushProvider>(factor.PushProvider!);
        var raw = _crypto.Decrypt(factor.Secret, factor.Binding);
        string token;
        try
        {
            token = Encoding.UTF8.GetString(raw);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }

        await _push[provider].SendAsync(new PushMessage(_auth.TenantId, provider, token, push.Reference, push.Choices, expires), ct);
    }

    /// <summary>Loads a login or step-up challenge together with its owner.</summary>
    public async Task<(MfaChallenge Challenge, AuthUser User)?> LoadAsync(string challengeId, CancellationToken ct)
    {
        var challenge = await _auth.Challenges.GetAsync(_auth.TenantId, challengeId, ct);
        if (challenge is null || challenge.FactorType is null)
        {
            return null;
        }

        if (challenge.Purpose == MfaChallengePurpose.Login)
        {
            var parent = challenge.ParentId is null ? null : await _auth.Challenges.GetAsync(_auth.TenantId, challenge.ParentId, ct);
            if (parent is not { Purpose: MfaChallengePurpose.PreAuth, EnrollmentRequired: false } || parent.UserId != challenge.UserId)
            {
                return null;
            }
        }
        else if (challenge.Purpose == MfaChallengePurpose.StepUp)
        {
            var principal = _auth.Http.User;
            var context = JwtTokenIssuer.ReadContext(principal);
            if (AuthService.UserIdOf(principal) != challenge.UserId || context is null || context.SessionId != challenge.SessionId)
            {
                return null;
            }
        }
        else
        {
            return null;
        }

        var user = await _auth.LoadChallengeUserAsync(challenge, ct);
        return user is null ? null : (challenge, user);
    }

    public async Task<IResult> VerifyAsync(
        MfaChallenge challenge,
        AuthUser user,
        string? code,
        WebAuthnAssertion? assertion,
        bool rememberDevice,
        string? deviceName,
        CancellationToken ct)
    {
        var type = challenge.FactorType!.Value;
        var extra = Array.Empty<string>();
        var factorId = challenge.FactorId;
        string? failure = null;

        if (type == MfaFactorType.Push)
        {
            switch (challenge.Push?.Status)
            {
                case PushChallengeStatus.Pending:
                    return Results.Json(new { status = "pending", expiresAt = challenge.ExpiresAt }, statusCode: StatusCodes.Status202Accepted);
                case PushChallengeStatus.Approved:
                    if (factorId is null || await _auth.GetFactorAsync(user.Id, factorId.Value, "Active", ct) is null)
                    {
                        failure = "FactorRevoked";
                    }

                    break;
                default:
                    failure = "PushDenied";
                    break;
            }

            if (failure is not null)
            {
                await _auth.Challenges.RemoveAsync(_auth.TenantId, challenge.Id, ct);
                await _auth.AuditAsync(user.Id, "ChallengeVerified", "Failure", ct, failure, type, factorId, challenge.Ref);
                return AuthResults.Error(StatusCodes.Status403Forbidden, "push_denied", "The sign-in request was denied.");
            }
        }
        else
        {
            var attempt = await _auth.Challenges.TryBeginAttemptAsync(_auth.TenantId, challenge.Id, ct);
            if (attempt is null)
            {
                return AuthResults.InvalidChallenge();
            }

            if (challenge.ParentId is { } parentId && await _auth.Challenges.TryBeginAttemptAsync(_auth.TenantId, parentId, ct) is null)
            {
                await _auth.Challenges.RemoveAsync(_auth.TenantId, challenge.Id, ct);
                return AuthResults.InvalidChallenge();
            }

            switch (type)
            {
                case MfaFactorType.Totp:
                    var totp = await _auth.GetFactorAsync(user.Id, factorId!.Value, "Active", ct);
                    failure = totp is not null && await VerifyTotpAsync(totp, code, ct) ? null : "InvalidCode";
                    break;
                case MfaFactorType.EmailOtp:
                    var email = await _auth.GetFactorAsync(user.Id, factorId!.Value, "Active", ct);
                    failure = email is not null && _otp.Verify(attempt, code) ? null : "InvalidCode";
                    break;
                case MfaFactorType.RecoveryCode:
                    failure = await _recovery.ConsumeAsync(user, code, challenge.Ref, ct) ? null : "InvalidCode";
                    break;
                case MfaFactorType.WebAuthn:
                    var result = await VerifyWebAuthnAsync(attempt, user, assertion, ct);
                    failure = result.Failure;
                    factorId = result.FactorId;
                    extra = result.UserVerified ? [AuthMethods.UserPresence] : [];
                    break;
                default:
                    failure = "UnsupportedFactor";
                    break;
            }

            if (failure is not null)
            {
                await _auth.RecordFailureAsync(user, ct);
                await _auth.AuditAsync(user.Id, "ChallengeVerified", "Failure", ct, failure, type, factorId, challenge.Ref);
                if (attempt.Attempts >= attempt.MaxAttempts)
                {
                    await _auth.Challenges.RemoveAsync(_auth.TenantId, challenge.Id, ct);
                }

                return AuthResults.InvalidCode();
            }
        }

        if (await _auth.Challenges.TryConsumeAsync(_auth.TenantId, challenge.Id, ct) is null)
        {
            return AuthResults.InvalidChallenge();
        }

        if (challenge.ParentId is { } parent && await _auth.Challenges.TryConsumeAsync(_auth.TenantId, parent, ct) is null)
        {
            return AuthResults.InvalidChallenge();
        }

        if (factorId is { } used)
        {
            await _auth.Db.ExecuteAsync(
                "UPDATE dbo.tbl_ID_MfaFactor SET LastUsedAtUtc = SYSUTCDATETIME() WHERE TenantId = @TenantId AND UserId = @UserId AND Id = @Id",
                new { _auth.TenantId, UserId = user.Id, Id = used }, ct);
        }

        var methods = AuthService.WithFactor(challenge.CompletedMethods, type, extra);
        if (challenge.Purpose == MfaChallengePurpose.StepUp)
        {
            var now = DateTimeOffset.FromUnixTimeSeconds(_auth.Now.ToUnixTimeSeconds());
            var context = new AuthContext(methods, AuthLevels.StepUp, now, challenge.SessionId!);
            user.Roles = await _auth.LoadRoleCodesAsync(user.Id, ct);
            var access = _auth.Issuer.Issue(user.Subject, context);
            await _auth.Db.ExecuteAsync(
                "UPDATE dbo.tbl_ID_User SET AccessFailedCount = 0 WHERE TenantId = @TenantId AND Id = @Id",
                new { _auth.TenantId, user.Id }, ct);
            await _auth.AuditAsync(user.Id, "StepUpVerified", "Success", ct, factorType: type, factorId: factorId, challengeRef: challenge.Ref);
            return AuthResults.Ok(_auth.Http, new TokenResponse(access.Token, access.ExpiresAt, null, null, context.Acr, methods, now));
        }

        var tokens = await _auth.StartSessionAsync(user, methods, AuthLevels.MultiFactor, ct);
        if (rememberDevice && type != MfaFactorType.RecoveryCode)
        {
            tokens = tokens with { TrustedDeviceToken = await _auth.RememberDeviceAsync(user, deviceName, ct) };
        }

        await _auth.AuditAsync(user.Id, "ChallengeVerified", "Success", ct, factorType: type, factorId: factorId, challengeRef: challenge.Ref);
        return AuthResults.Ok(_auth.Http, tokens);
    }

    /// <summary>Verifies a TOTP code and atomically records the used time step.</summary>
    public async Task<bool> VerifyTotpAsync(MfaFactor factor, string? code, CancellationToken ct)
    {
        var secret = _crypto.Decrypt(factor.Secret, factor.Binding);
        long step;
        try
        {
            if (!TotpHelper.Verify(secret, code, _auth.Now, factor.LastUsedTimeStep, out step,
                    factor.TotpDigits!.Value, factor.TotpPeriodSeconds!.Value, Enum.Parse<TotpAlgorithm>(factor.TotpAlgorithm!)))
            {
                return false;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }

        var updated = await _auth.Db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_MfaFactor SET LastUsedTimeStep = @Step
            WHERE TenantId = @TenantId AND UserId = @UserId AND Id = @Id
              AND (LastUsedTimeStep IS NULL OR LastUsedTimeStep < @Step)
            """,
            new { _auth.TenantId, factor.UserId, factor.Id, Step = step }, ct);
        return updated == 1;
    }

    private async Task<(string? Failure, Guid? FactorId, bool UserVerified)> VerifyWebAuthnAsync(
        MfaChallenge challenge, AuthUser user, WebAuthnAssertion? assertion, CancellationToken ct)
    {
        if (assertion is null || challenge.WebAuthn is not { } ceremony)
        {
            return ("MissingAssertion", challenge.FactorId, false);
        }

        try
        {
            var credentialHash = SHA256.HashData(WebAuthnHelper.Decode(assertion.CredentialId));
            var factor = (await _auth.GetActiveFactorsAsync(user.Id, ct)).FirstOrDefault(f =>
                f.Type == MfaFactorType.WebAuthn
                && f.RpId == ceremony.RpId
                && (challenge.FactorId is null || f.Id == challenge.FactorId)
                && CryptographicOperations.FixedTimeEquals(f.CredentialIdHash!, credentialHash));
            if (factor is null)
            {
                return ("UnknownCredential", challenge.FactorId, false);
            }

            if (!string.IsNullOrEmpty(assertion.UserHandle)
                && (factor.UserHandle is null || !CryptographicOperations.FixedTimeEquals(factor.UserHandle, WebAuthnHelper.Decode(assertion.UserHandle))))
            {
                return ("UserHandleMismatch", factor.Id, false);
            }

            var result = _webAuthn.FinishAssertion(
                _auth.TenantId, ceremony, assertion.ClientDataJson, assertion.AuthenticatorData, assertion.Signature,
                factor.PublicKey!, factor.CoseAlgorithm!.Value, factor.SignCount!.Value, factor.IsBackupEligible);

            var updated = await _auth.Db.ExecuteAsync(
                """
                UPDATE dbo.tbl_ID_MfaFactor SET SignCount = @NewCount, IsBackedUp = @IsBackedUp
                WHERE TenantId = @TenantId AND UserId = @UserId AND Id = @Id AND Status = 'Active' AND SignCount = @OldCount
                """,
                new { _auth.TenantId, UserId = user.Id, factor.Id, NewCount = result.SignCount, result.IsBackedUp, OldCount = factor.SignCount.Value }, ct);
            return updated == 1 ? (null, factor.Id, result.UserVerified) : ("SignCountConflict", factor.Id, false);
        }
        catch (WebAuthnException ex)
        {
            return (ex.Message, challenge.FactorId, false);
        }
    }
}

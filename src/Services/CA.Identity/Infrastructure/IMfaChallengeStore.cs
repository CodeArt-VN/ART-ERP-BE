using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CA.Identity.Infrastructure;

/// <summary>Second-factor mechanism. Names match <c>dbo.tbl_ID_MfaFactor.FactorType</c>.</summary>
public enum MfaFactorType
{
    /// <summary>FIDO2/WebAuthn passkey.</summary>
    WebAuthn,

    /// <summary>RFC 6238 authenticator app.</summary>
    Totp,

    /// <summary>Push approval with number matching.</summary>
    Push,

    /// <summary>One-time code sent by email.</summary>
    EmailOtp,

    /// <summary>Single-use recovery code.</summary>
    RecoveryCode
}

/// <summary>What a stored challenge authorizes.</summary>
public enum MfaChallengePurpose
{
    /// <summary>Pre-authentication session created after the first factor succeeded.</summary>
    PreAuth,

    /// <summary>Factor challenge that completes a login.</summary>
    Login,

    /// <summary>Factor challenge that elevates an existing session.</summary>
    StepUp,

    /// <summary>Enrollment ceremony, such as a WebAuthn registration.</summary>
    Enrollment
}

/// <summary>Decision state of a push challenge.</summary>
public enum PushChallengeStatus
{
    /// <summary>Waiting for the device.</summary>
    Pending,

    /// <summary>The device selected the matching number.</summary>
    Approved,

    /// <summary>The device denied the request or selected a wrong number.</summary>
    Denied
}

/// <summary>Number-matching state of a push challenge.</summary>
/// <param name="Reference">Identifier sent to the device; it cannot be used to redeem the challenge.</param>
/// <param name="ChallengeRef">Audit reference of the challenge this number is bound to.</param>
/// <param name="MatchingNumber">Two- or three-digit number shown to the initiating client.</param>
/// <param name="Choices">Shuffled numbers offered on the device, including <paramref name="MatchingNumber"/>.</param>
/// <param name="Status">Current decision.</param>
public sealed record PushChallenge(
    string Reference,
    string ChallengeRef,
    string MatchingNumber,
    IReadOnlyList<string> Choices,
    PushChallengeStatus Status = PushChallengeStatus.Pending)
{
    /// <summary>Creates number-matching state bound to a challenge.</summary>
    /// <param name="challengeId">Challenge identifier held by the initiating client.</param>
    /// <param name="digits">Length of the matching number, 2 or 3.</param>
    /// <returns>The push challenge state.</returns>
    public static PushChallenge Create(string challengeId, int digits = 2)
    {
        ArgumentException.ThrowIfNullOrEmpty(challengeId);
        if (digits is not (2 or 3))
        {
            throw new ArgumentOutOfRangeException(nameof(digits), "Push matching number must have 2 or 3 digits.");
        }

        var min = digits == 2 ? 10 : 100;
        var max = digits == 2 ? 100 : 1000;
        var numbers = new List<string>(3);
        while (numbers.Count < 3)
        {
            var candidate = RandomNumberGenerator.GetInt32(min, max).ToString(CultureInfo.InvariantCulture);
            if (!numbers.Contains(candidate))
            {
                numbers.Add(candidate);
            }
        }

        var matching = numbers[0];
        var choices = numbers.ToArray();
        RandomNumberGenerator.Shuffle(choices.AsSpan());
        return new PushChallenge(MfaChallenge.NewId(), MfaChallenge.ToRef(challengeId), matching, choices);
    }

    /// <summary>Checks whether the device selection matches this challenge.</summary>
    /// <param name="challengeRef">Audit reference of the challenge being answered.</param>
    /// <param name="selection">Number selected on the device.</param>
    /// <returns><see langword="true"/> when the selection matches the number bound to the challenge.</returns>
    public bool Matches(string challengeRef, string? selection)
    {
        if (Status != PushChallengeStatus.Pending
            || string.IsNullOrEmpty(selection)
            || !string.Equals(ChallengeRef, challengeRef, StringComparison.Ordinal))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(MatchingNumber),
            Encoding.UTF8.GetBytes(selection));
    }

    /// <summary>Describes the push challenge without revealing the matching number.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"PushChallenge {{ ChallengeRef = {ChallengeRef}, Status = {Status} }}";
}

/// <summary>WebAuthn ceremony state kept between Begin and Finish.</summary>
/// <param name="Challenge">Random challenge bytes.</param>
/// <param name="RpId">Relying party identifier chosen from the tenant allowlist.</param>
/// <param name="Origin">Origin chosen from the tenant allowlist.</param>
/// <param name="UserHandle">User handle used for registration, if any.</param>
public sealed record WebAuthnCeremony(byte[] Challenge, string RpId, string Origin, byte[]? UserHandle = null);

/// <summary>Short-lived, tenant-scoped MFA challenge state.</summary>
public sealed record MfaChallenge
{
    /// <summary>Opaque identifier held by the initiating client.</summary>
    public required string Id { get; init; }

    /// <summary>Tenant that owns the challenge.</summary>
    public required string TenantId { get; init; }

    /// <summary>User the challenge belongs to.</summary>
    public required string UserId { get; init; }

    /// <summary>What the challenge authorizes.</summary>
    public required MfaChallengePurpose Purpose { get; init; }

    /// <summary>Security stamp of the user when the challenge was created.</summary>
    public required string SecurityStamp { get; init; }

    /// <summary>Creation time.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Time after which the challenge is invalid.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>Factor being verified, or <see langword="null"/> for a pre-auth session.</summary>
    public MfaFactorType? FactorType { get; init; }

    /// <summary>Specific factor row, when one was selected.</summary>
    public Guid? FactorId { get; init; }

    /// <summary>Pre-auth session this factor challenge belongs to.</summary>
    public string? ParentId { get; init; }

    /// <summary>Authentication methods already completed, in RFC 8176 form.</summary>
    public IReadOnlyList<string> CompletedMethods { get; init; } = [];

    /// <summary>Session being elevated by a step-up challenge.</summary>
    public string? SessionId { get; init; }

    /// <summary>Assurance level requested by a step-up challenge.</summary>
    public string? RequiredAcr { get; init; }

    /// <summary>Whether this pre-auth session may only enroll the user's first factor.</summary>
    public bool EnrollmentRequired { get; init; }

    /// <summary>Number of factor challenges created from this pre-auth session.</summary>
    public int ChallengesCreated { get; init; }

    /// <summary>Number of verification attempts already used.</summary>
    public int Attempts { get; init; }

    /// <summary>Maximum number of verification attempts.</summary>
    public int MaxAttempts { get; init; } = 5;

    /// <summary>Salted hash of the delivered one-time code.</summary>
    public SaltedHash? Otp { get; init; }

    /// <summary>WebAuthn ceremony state.</summary>
    public WebAuthnCeremony? WebAuthn { get; init; }

    /// <summary>Push number-matching state.</summary>
    public PushChallenge? Push { get; init; }

    /// <summary>Version used for optimistic concurrency.</summary>
    public long Version { get; init; }

    /// <summary>Non-secret reference suitable for audit logs.</summary>
    public string Ref => ToRef(Id);

    /// <summary>Creates a new unguessable challenge identifier.</summary>
    /// <returns>A Base64Url-encoded 256-bit identifier.</returns>
    public static string NewId() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>Derives the non-secret audit reference of a challenge identifier.</summary>
    /// <param name="id">Challenge identifier.</param>
    /// <returns>A hexadecimal SHA-256 digest.</returns>
    public static string ToRef(string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)));
    }

    /// <summary>Describes the challenge without revealing its identifier.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"MfaChallenge {{ Ref = {Ref}, Purpose = {Purpose}, FactorType = {FactorType} }}";
}

/// <summary>Stores short-lived MFA challenges. Every lookup is scoped to a tenant.</summary>
public interface IMfaChallengeStore
{
    /// <summary>Stores a new challenge.</summary>
    /// <param name="challenge">Challenge to store.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the challenge is stored.</returns>
    Task CreateAsync(MfaChallenge challenge, CancellationToken cancellationToken = default);

    /// <summary>Reads a live challenge.</summary>
    /// <param name="tenantId">Tenant of the current request.</param>
    /// <param name="id">Challenge identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The challenge, or <see langword="null"/> when missing or expired.</returns>
    Task<MfaChallenge?> GetAsync(string tenantId, string id, CancellationToken cancellationToken = default);

    /// <summary>Finds a live push challenge by the reference sent to the device.</summary>
    /// <param name="tenantId">Tenant of the current request.</param>
    /// <param name="pushReference">Push reference.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The challenge, or <see langword="null"/> when missing or expired.</returns>
    Task<MfaChallenge?> FindByPushReferenceAsync(string tenantId, string pushReference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically reserves one verification attempt before the answer is checked.
    /// The challenge is removed once no attempts remain.
    /// </summary>
    /// <param name="tenantId">Tenant of the current request.</param>
    /// <param name="id">Challenge identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The updated challenge, or <see langword="null"/> when missing, expired, or exhausted.</returns>
    Task<MfaChallenge?> TryBeginAttemptAsync(string tenantId, string id, CancellationToken cancellationToken = default);

    /// <summary>Replaces a challenge when its stored version still equals <see cref="MfaChallenge.Version"/>.</summary>
    /// <param name="challenge">New state carrying the version that was read.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The stored state, or <see langword="null"/> on conflict, absence, or expiry.</returns>
    Task<MfaChallenge?> TryUpdateAsync(MfaChallenge challenge, CancellationToken cancellationToken = default);

    /// <summary>Atomically removes and returns a live challenge so it is redeemed only once.</summary>
    /// <param name="tenantId">Tenant of the current request.</param>
    /// <param name="id">Challenge identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The consumed challenge, or <see langword="null"/> when missing or expired.</returns>
    Task<MfaChallenge?> TryConsumeAsync(string tenantId, string id, CancellationToken cancellationToken = default);

    /// <summary>Removes a challenge if it exists.</summary>
    /// <param name="tenantId">Tenant of the current request.</param>
    /// <param name="id">Challenge identifier.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the challenge is removed.</returns>
    Task RemoveAsync(string tenantId, string id, CancellationToken cancellationToken = default);
}

/// <summary>In-memory MFA challenge store for a single API instance.</summary>
public sealed class MemoryMfaChallengeStore : IMfaChallengeStore
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);
    private const int MaxEntries = 100_000;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, MfaChallenge> _challenges = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _byPushReference = new(StringComparer.Ordinal);
    private readonly TimeProvider _time;
    private DateTimeOffset _nextSweep;

    /// <summary>Creates the store.</summary>
    /// <param name="time">Clock used for expiry.</param>
    public MemoryMfaChallengeStore(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        _nextSweep = _time.GetUtcNow().Add(SweepInterval);
    }

    /// <inheritdoc />
    public Task CreateAsync(MfaChallenge challenge, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        ArgumentException.ThrowIfNullOrWhiteSpace(challenge.Id);
        ArgumentException.ThrowIfNullOrWhiteSpace(challenge.TenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(challenge.UserId);
        cancellationToken.ThrowIfCancellationRequested();

        var now = _time.GetUtcNow();
        if (challenge.ExpiresAt <= now || challenge.MaxAttempts <= 0)
        {
            throw new ArgumentException("Challenge must expire in the future and allow at least one attempt.", nameof(challenge));
        }

        var stored = Snapshot(challenge with { TenantId = challenge.TenantId.Trim(), Version = 0, Attempts = 0 });
        var key = stored.Ref;
        lock (_gate)
        {
            if (now >= _nextSweep || _challenges.Count >= MaxEntries)
            {
                SweepExpired(now);
            }

            if (_challenges.Count >= MaxEntries)
            {
                throw new InvalidOperationException("Too many active MFA challenges.");
            }

            if (_challenges.ContainsKey(key)
                || (stored.Push is not null && _byPushReference.ContainsKey(stored.Push.Reference)))
            {
                throw new InvalidOperationException("MFA challenge already exists.");
            }

            _challenges[key] = stored;
            if (stored.Push is not null)
            {
                _byPushReference[stored.Push.Reference] = key;
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<MfaChallenge?> GetAsync(string tenantId, string id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return Task.FromResult(Find(tenantId, id, out var stored) ? Snapshot(stored) : null);
        }
    }

    /// <inheritdoc />
    public Task<MfaChallenge?> FindByPushReferenceAsync(string tenantId, string pushReference, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(pushReference))
        {
            return Task.FromResult<MfaChallenge?>(null);
        }

        lock (_gate)
        {
            return Task.FromResult(
                _byPushReference.TryGetValue(pushReference, out var key) && FindByKey(tenantId, key, out var stored)
                    ? Snapshot(stored)
                    : null);
        }
    }

    /// <inheritdoc />
    public Task<MfaChallenge?> TryBeginAttemptAsync(string tenantId, string id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!Find(tenantId, id, out var stored))
            {
                return Task.FromResult<MfaChallenge?>(null);
            }

            var key = stored.Ref;
            if (stored.Attempts >= stored.MaxAttempts)
            {
                Remove(key, stored);
                return Task.FromResult<MfaChallenge?>(null);
            }

            var updated = stored with { Attempts = stored.Attempts + 1, Version = stored.Version + 1 };
            _challenges[key] = updated;
            return Task.FromResult<MfaChallenge?>(Snapshot(updated));
        }
    }

    /// <inheritdoc />
    public Task<MfaChallenge?> TryUpdateAsync(MfaChallenge challenge, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!Find(challenge.TenantId, challenge.Id, out var stored) || stored.Version != challenge.Version)
            {
                return Task.FromResult<MfaChallenge?>(null);
            }

            if (!string.Equals(stored.Push?.Reference, challenge.Push?.Reference, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The push reference of an MFA challenge cannot change.");
            }

            // Identity, expiry, and the attempt budget are fixed at creation.
            var updated = Snapshot(challenge with
            {
                TenantId = stored.TenantId,
                UserId = stored.UserId,
                Purpose = stored.Purpose,
                SecurityStamp = stored.SecurityStamp,
                CreatedAt = stored.CreatedAt,
                ExpiresAt = stored.ExpiresAt,
                ParentId = stored.ParentId,
                SessionId = stored.SessionId,
                FactorType = stored.FactorType,
                FactorId = stored.FactorId,
                EnrollmentRequired = stored.EnrollmentRequired,
                RequiredAcr = stored.RequiredAcr,
                MaxAttempts = stored.MaxAttempts,
                Attempts = Math.Max(stored.Attempts, challenge.Attempts),
                Version = stored.Version + 1
            });
            _challenges[stored.Ref] = updated;
            return Task.FromResult<MfaChallenge?>(Snapshot(updated));
        }
    }

    /// <inheritdoc />
    public Task<MfaChallenge?> TryConsumeAsync(string tenantId, string id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!Find(tenantId, id, out var stored))
            {
                return Task.FromResult<MfaChallenge?>(null);
            }

            Remove(stored.Ref, stored);
            return Task.FromResult<MfaChallenge?>(stored);
        }
    }

    /// <inheritdoc />
    public Task RemoveAsync(string tenantId, string id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (Find(tenantId, id, out var stored))
            {
                Remove(stored.Ref, stored);
            }
        }

        return Task.CompletedTask;
    }

    private bool Find(string tenantId, string id, out MfaChallenge stored)
    {
        stored = null!;
        return !string.IsNullOrEmpty(id) && FindByKey(tenantId, MfaChallenge.ToRef(id), out stored);
    }

    private bool FindByKey(string tenantId, string key, out MfaChallenge stored)
    {
        stored = null!;
        if (string.IsNullOrWhiteSpace(tenantId)
            || !_challenges.TryGetValue(key, out var found)
            || !string.Equals(found.TenantId, tenantId.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (found.ExpiresAt <= _time.GetUtcNow())
        {
            Remove(key, found);
            return false;
        }

        stored = found;
        return true;
    }

    private void Remove(string key, MfaChallenge stored)
    {
        _challenges.Remove(key);
        if (stored.Push is not null)
        {
            _byPushReference.Remove(stored.Push.Reference);
        }
    }

    private void SweepExpired(DateTimeOffset now)
    {
        _nextSweep = now.Add(SweepInterval);
        foreach (var (key, stored) in _challenges.Where(pair => pair.Value.ExpiresAt <= now).ToList())
        {
            Remove(key, stored);
        }
    }

    private static MfaChallenge Snapshot(MfaChallenge challenge) => challenge with
    {
        CompletedMethods = [.. challenge.CompletedMethods],
        Otp = challenge.Otp is null
            ? null
            : new SaltedHash((byte[])challenge.Otp.Hash.Clone(), (byte[])challenge.Otp.Salt.Clone()),
        WebAuthn = challenge.WebAuthn is null
            ? null
            : challenge.WebAuthn with
            {
                Challenge = (byte[])challenge.WebAuthn.Challenge.Clone(),
                UserHandle = (byte[]?)challenge.WebAuthn.UserHandle?.Clone()
            },
        Push = challenge.Push is null ? null : challenge.Push with { Choices = [.. challenge.Push.Choices] }
    };
}

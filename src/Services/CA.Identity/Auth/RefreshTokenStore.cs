using System.Security.Cryptography;
using System.Text;

namespace CA.Identity.Auth;

/// <summary>Stored state of an issued refresh token.</summary>
public sealed class RefreshTokenRecord
{
    /// <summary>Tenant the token was issued for.</summary>
    public required string TenantId { get; init; }

    /// <summary>Identifier of the user who owns the token.</summary>
    public required string UserId { get; init; }

    /// <summary>User name at the time the token was issued.</summary>
    public required string UserName { get; init; }

    /// <summary>Time after which the token is no longer valid.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }
}

/// <summary>Issues, redeems, and revokes tenant-scoped refresh tokens.</summary>
public interface IRefreshTokenStore
{
    /// <summary>Issues a new refresh token.</summary>
    /// <param name="tenantId">Tenant of the user.</param>
    /// <param name="userId">Identifier of the user.</param>
    /// <param name="userName">Name of the user.</param>
    /// <param name="lifetime">How long the token stays valid.</param>
    /// <returns>The raw refresh token to send to the client.</returns>
    string Issue(string tenantId, string userId, string userName, TimeSpan lifetime);

    /// <summary>Atomically consumes a refresh token so it can be used only once.</summary>
    /// <param name="tenantId">Tenant of the current request.</param>
    /// <param name="refreshToken">Raw refresh token.</param>
    /// <param name="record">The consumed token state when successful.</param>
    /// <returns><see langword="true"/> when the token was valid for <paramref name="tenantId"/>.</returns>
    bool TryRedeem(string tenantId, string refreshToken, out RefreshTokenRecord record);

    /// <summary>Revokes one refresh token of the given tenant.</summary>
    /// <param name="tenantId">Tenant of the current request.</param>
    /// <param name="refreshToken">Raw refresh token.</param>
    void Revoke(string tenantId, string refreshToken);

    /// <summary>Revokes every refresh token of a user within a tenant.</summary>
    /// <param name="tenantId">Tenant of the user.</param>
    /// <param name="userId">Identifier of the user.</param>
    void RevokeAllForUser(string tenantId, string userId);
}

/// <summary>
/// In-memory refresh token store for a single API instance. Tokens are stored hashed.
/// </summary>
public sealed class MemoryRefreshTokenStore : IRefreshTokenStore
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, RefreshTokenRecord> _tokens = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _byUser = new(StringComparer.Ordinal);
    private DateTimeOffset _nextSweep = DateTimeOffset.UtcNow.Add(SweepInterval);

    /// <inheritdoc />
    public string Issue(string tenantId, string userId, string userName, TimeSpan lifetime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var hash = Hash(raw);
        var now = DateTimeOffset.UtcNow;
        var record = new RefreshTokenRecord
        {
            TenantId = tenantId.Trim(),
            UserId = userId,
            UserName = userName,
            ExpiresAt = now.Add(lifetime)
        };

        lock (_gate)
        {
            if (now >= _nextSweep)
            {
                SweepExpired(now);
            }

            _tokens[hash] = record;
            var key = UserKey(record.TenantId, userId);
            if (!_byUser.TryGetValue(key, out var set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                _byUser[key] = set;
            }

            set.Add(hash);
        }

        return raw;
    }

    /// <inheritdoc />
    public bool TryRedeem(string tenantId, string refreshToken, out RefreshTokenRecord record)
    {
        record = null!;
        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(refreshToken))
        {
            return false;
        }

        var hash = Hash(refreshToken);
        lock (_gate)
        {
            if (!_tokens.TryGetValue(hash, out var stored) || !SameTenant(stored.TenantId, tenantId))
            {
                return false;
            }

            Remove(hash, stored);
            if (stored.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                return false;
            }

            record = stored;
            return true;
        }
    }

    /// <inheritdoc />
    public void Revoke(string tenantId, string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = Hash(refreshToken);
        lock (_gate)
        {
            if (_tokens.TryGetValue(hash, out var stored) && SameTenant(stored.TenantId, tenantId))
            {
                Remove(hash, stored);
            }
        }
    }

    /// <inheritdoc />
    public void RevokeAllForUser(string tenantId, string userId)
    {
        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        lock (_gate)
        {
            if (!_byUser.Remove(UserKey(tenantId, userId), out var set))
            {
                return;
            }

            foreach (var hash in set)
            {
                _tokens.Remove(hash);
            }
        }
    }

    private void Remove(string hash, RefreshTokenRecord stored)
    {
        _tokens.Remove(hash);
        var key = UserKey(stored.TenantId, stored.UserId);
        if (_byUser.TryGetValue(key, out var set))
        {
            set.Remove(hash);
            if (set.Count == 0)
            {
                _byUser.Remove(key);
            }
        }
    }

    private void SweepExpired(DateTimeOffset now)
    {
        _nextSweep = now.Add(SweepInterval);
        var expired = _tokens.Where(pair => pair.Value.ExpiresAt <= now).ToList();
        foreach (var (hash, stored) in expired)
        {
            Remove(hash, stored);
        }
    }

    private static bool SameTenant(string stored, string requested)
        => string.Equals(stored, requested.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string UserKey(string tenantId, string userId)
    {
        var tenant = tenantId.Trim().ToUpperInvariant();
        return $"{tenant.Length}:{tenant}:{userId}";
    }

    private static string Hash(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes);
    }
}

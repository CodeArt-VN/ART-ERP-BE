using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace CA.Identity.Auth;

public sealed class RefreshTokenRecord
{
    public required string UserId { get; init; }

    public required string UserName { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}

public interface IRefreshTokenStore
{
    string Issue(string userId, string userName, TimeSpan lifetime);

    bool TryRedeem(string refreshToken, out RefreshTokenRecord record);

    void Revoke(string refreshToken);

    void RevokeAllForUser(string userId);
}

/// <summary>
/// In-memory refresh token store for a single API instance. Tokens are stored hashed.
/// </summary>
public sealed class MemoryRefreshTokenStore : IRefreshTokenStore
{
    private readonly ConcurrentDictionary<string, RefreshTokenRecord> _tokens = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _byUser = new(StringComparer.Ordinal);

    public string Issue(string userId, string userName, TimeSpan lifetime)
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var hash = Hash(raw);
        var record = new RefreshTokenRecord
        {
            UserId = userId,
            UserName = userName,
            ExpiresAt = DateTimeOffset.UtcNow.Add(lifetime)
        };
        _tokens[hash] = record;
        var set = _byUser.GetOrAdd(userId, _ => new ConcurrentDictionary<string, byte>(StringComparer.Ordinal));
        set[hash] = 0;
        return raw;
    }

    public bool TryRedeem(string refreshToken, out RefreshTokenRecord record)
    {
        record = null!;
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return false;
        }

        var hash = Hash(refreshToken);
        if (!_tokens.TryGetValue(hash, out var stored))
        {
            return false;
        }

        if (stored.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            Revoke(refreshToken);
            return false;
        }

        record = stored;
        return true;
    }

    public void Revoke(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = Hash(refreshToken);
        if (_tokens.TryRemove(hash, out var stored)
            && _byUser.TryGetValue(stored.UserId, out var set))
        {
            set.TryRemove(hash, out _);
        }
    }

    public void RevokeAllForUser(string userId)
    {
        if (!_byUser.TryRemove(userId, out var set))
        {
            return;
        }

        foreach (var hash in set.Keys)
        {
            _tokens.TryRemove(hash, out _);
        }
    }

    private static string Hash(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes);
    }
}

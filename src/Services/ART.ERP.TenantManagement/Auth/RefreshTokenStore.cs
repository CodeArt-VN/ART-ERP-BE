using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace ART.ERP.TenantManagement.Auth;

public sealed class RefreshTokenRecord
{
    public required int TenantId { get; init; }

    public required int ClientKeyId { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}

public interface IRefreshTokenStore
{
    string Issue(int tenantId, int clientKeyId, TimeSpan lifetime);

    bool TryRedeem(string refreshToken, out RefreshTokenRecord record);

    void Revoke(string refreshToken);

    void RevokeAllForKey(int clientKeyId);
}

public sealed class MemoryRefreshTokenStore : IRefreshTokenStore
{
    private readonly ConcurrentDictionary<string, RefreshTokenRecord> _tokens = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<int, ConcurrentDictionary<string, byte>> _byKey = new();

    public string Issue(int tenantId, int clientKeyId, TimeSpan lifetime)
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var hash = Hash(raw);
        var record = new RefreshTokenRecord
        {
            TenantId = tenantId,
            ClientKeyId = clientKeyId,
            ExpiresAt = DateTimeOffset.UtcNow.Add(lifetime)
        };
        _tokens[hash] = record;
        _byKey.GetOrAdd(clientKeyId, _ => new ConcurrentDictionary<string, byte>(StringComparer.Ordinal))[hash] = 0;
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
        if (!_tokens.TryRemove(hash, out var found))
        {
            return false;
        }

        if (_byKey.TryGetValue(found.ClientKeyId, out var set))
        {
            set.TryRemove(hash, out _);
        }

        if (found.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            return false;
        }

        record = found;
        return true;
    }

    public void Revoke(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = Hash(refreshToken);
        if (_tokens.TryRemove(hash, out var found) && _byKey.TryGetValue(found.ClientKeyId, out var set))
        {
            set.TryRemove(hash, out _);
        }
    }

    public void RevokeAllForKey(int clientKeyId)
    {
        if (!_byKey.TryRemove(clientKeyId, out var set))
        {
            return;
        }

        foreach (var hash in set.Keys)
        {
            _tokens.TryRemove(hash, out _);
        }
    }

    private static string Hash(string raw)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }
}

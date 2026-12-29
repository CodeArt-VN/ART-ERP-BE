using System.Security.Cryptography;
using CA.DAL;

namespace CA.Identity.Infrastructure;

/// <summary>Generates and consumes single-use recovery codes.</summary>
internal sealed class RecoveryCodeService
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int Length = 12;

    private readonly AuthService _auth;
    private readonly EnvelopeCrypto _crypto;

    public RecoveryCodeService(AuthService auth, EnvelopeCrypto crypto)
    {
        _auth = auth;
        _crypto = crypto;
    }

    public async Task<int> CountAvailableAsync(string userId, CancellationToken ct)
        => await _auth.Db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1) FROM dbo.tbl_ID_RecoveryCode
            WHERE TenantId = @TenantId AND UserId = @UserId AND ConsumedAtUtc IS NULL AND RevokedAtUtc IS NULL
            """,
            new { _auth.TenantId, UserId = userId }, ct);

    /// <summary>Replaces the user's recovery codes. Call inside a transaction.</summary>
    public async Task<IReadOnlyList<string>> ReplaceAsync(AuthUser user, int count, CancellationToken ct)
    {
        var batchId = Guid.NewGuid();
        await _auth.Db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_RecoveryCode SET RevokedAtUtc = SYSUTCDATETIME()
            WHERE TenantId = @TenantId AND UserId = @UserId AND ConsumedAtUtc IS NULL AND RevokedAtUtc IS NULL
            """,
            new { _auth.TenantId, UserId = user.Id }, ct);

        var codes = new List<string>(count);
        var context = Context(user.Id);
        for (var i = 0; i < count; i++)
        {
            var raw = RandomNumberGenerator.GetString(Alphabet, Length);
            var hash = _crypto.HashSecret(raw, context);
            await _auth.Db.ExecuteAsync(
                """
                INSERT INTO dbo.tbl_ID_RecoveryCode (TenantId, UserId, BatchId, CodeHash, Salt)
                VALUES (@TenantId, @UserId, @BatchId, @CodeHash, @Salt)
                """,
                new { _auth.TenantId, UserId = user.Id, BatchId = batchId, CodeHash = hash.Hash, hash.Salt }, ct);
            codes.Add($"{raw[..4]}-{raw[4..8]}-{raw[8..]}");
        }

        return codes;
    }

    /// <summary>Consumes one recovery code in a transaction.</summary>
    public async Task<bool> ConsumeAsync(AuthUser user, string? code, string? challengeRef, CancellationToken ct)
    {
        var normalized = Normalize(code);
        if (normalized is null)
        {
            return false;
        }

        await using var tx = await _auth.Db.BeginTransactionAsync(ct);
        var rows = await _auth.Db.QueryAsync<RecoveryRow>(
            """
            SELECT Id, CodeHash, Salt FROM dbo.tbl_ID_RecoveryCode WITH (UPDLOCK, HOLDLOCK)
            WHERE TenantId = @TenantId AND UserId = @UserId AND ConsumedAtUtc IS NULL AND RevokedAtUtc IS NULL
            """,
            new { _auth.TenantId, UserId = user.Id }, ct, role: DbRole.Primary);

        var context = Context(user.Id);
        Guid? match = null;
        foreach (var row in rows)
        {
            if (_crypto.VerifySecret(normalized, new SaltedHash(row.CodeHash, row.Salt), context))
            {
                match = row.Id;
            }
        }

        if (match is null)
        {
            await tx.RollbackAsync(ct);
            return false;
        }

        var updated = await _auth.Db.ExecuteAsync(
            """
            UPDATE dbo.tbl_ID_RecoveryCode SET ConsumedAtUtc = SYSUTCDATETIME(), ConsumedFromIp = @Ip
            WHERE TenantId = @TenantId AND UserId = @UserId AND Id = @Id AND ConsumedAtUtc IS NULL AND RevokedAtUtc IS NULL
            """,
            new { _auth.TenantId, UserId = user.Id, Id = match.Value, Ip = _auth.ClientIp }, ct);
        if (updated != 1)
        {
            await tx.RollbackAsync(ct);
            return false;
        }

        await _auth.AuditAsync(user.Id, "RecoveryCodeConsumed", "Success", ct, factorType: MfaFactorType.RecoveryCode, challengeRef: challengeRef);
        await tx.CommitAsync(ct);
        return true;
    }

    private string Context(string userId) => EnvelopeCrypto.Binding(_auth.TenantId, userId, Guid.Empty, "RecoveryCode");

    private static string? Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 32)
        {
            return null;
        }

        var normalized = new string(code.Where(c => c is not ('-' or ' ')).Select(char.ToUpperInvariant).ToArray());
        return normalized.Length == Length && normalized.All(Alphabet.Contains) ? normalized : null;
    }

    private sealed class RecoveryRow
    {
        public Guid Id { get; set; }
        public byte[] CodeHash { get; set; } = [];
        public byte[] Salt { get; set; } = [];
    }
}

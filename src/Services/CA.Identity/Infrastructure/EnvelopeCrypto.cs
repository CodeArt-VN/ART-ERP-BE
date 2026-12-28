using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CA.Identity.Infrastructure;

/// <summary>Envelope-encrypted secret together with the key version that wraps it.</summary>
/// <param name="Ciphertext">Serialized envelope.</param>
/// <param name="KeyVersion">Version of the key-encryption key.</param>
public sealed record EncryptedSecret(byte[] Ciphertext, int KeyVersion);

/// <summary>Salted hash of a one-time code.</summary>
/// <param name="Hash">HMAC-SHA256 digest.</param>
/// <param name="Salt">Random salt used for the digest.</param>
public sealed record SaltedHash(byte[] Hash, byte[] Salt);

/// <summary>
/// Envelope encryption for MFA secrets. Each secret gets a fresh data key, and that data key is
/// wrapped by a versioned key-encryption key from <c>Mfa:Encryption</c>.
/// </summary>
public sealed class EnvelopeCrypto
{
    private const byte FormatVersion = 1;
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int SaltSize = 16;
    private const int HeaderSize = 1 + sizeof(int);
    private const int WrappedKeySize = NonceSize + KeySize + TagSize;
    private const int DataOffset = HeaderSize + WrappedKeySize;

    private readonly Dictionary<int, byte[]> _keys = [];
    private readonly byte[] _hashKey;

    /// <summary>Loads the versioned key-encryption keys.</summary>
    /// <param name="configuration">Configuration holding the <c>Mfa:Encryption</c> section.</param>
    public EnvelopeCrypto(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection("Mfa:Encryption");

        foreach (var entry in section.GetSection("Keys").GetChildren())
        {
            if (!int.TryParse(entry.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version <= 0)
            {
                throw new InvalidOperationException("Mfa:Encryption:Keys entries must be named with a positive integer version.");
            }

            _keys[version] = DecodeKey(entry.Value, $"Mfa:Encryption:Keys:{version}");
        }

        CurrentKeyVersion = section.GetValue<int>("CurrentKeyVersion");
        if (!_keys.ContainsKey(CurrentKeyVersion))
        {
            throw new InvalidOperationException("Mfa:Encryption:CurrentKeyVersion must reference a configured key.");
        }

        // Recovery codes outlive key rotations, so their pepper is configured separately.
        _hashKey = DecodeKey(section["HashKey"], "Mfa:Encryption:HashKey");
    }

    /// <summary>Key version used for new encryptions.</summary>
    public int CurrentKeyVersion { get; }

    /// <summary>Builds the associated data that binds a ciphertext to its owner.</summary>
    /// <param name="tenantId">Tenant of the owner.</param>
    /// <param name="userId">Owner of the secret.</param>
    /// <param name="factorId">Factor the secret belongs to.</param>
    /// <param name="purpose">Purpose of the secret.</param>
    /// <returns>An unambiguous associated-data string.</returns>
    public static string Binding(string tenantId, string userId, Guid factorId, string purpose)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        var tenant = tenantId.Trim().ToUpperInvariant();
        return $"{tenant.Length}:{tenant}|{userId.Length}:{userId}|{factorId:N}|{purpose}";
    }

    /// <summary>Encrypts a secret under the current key version.</summary>
    /// <param name="plaintext">Secret to protect.</param>
    /// <param name="associatedData">Context that must match on decryption.</param>
    /// <returns>The encrypted envelope.</returns>
    public EncryptedSecret Encrypt(ReadOnlySpan<byte> plaintext, string associatedData)
    {
        if (plaintext.IsEmpty)
        {
            throw new ArgumentException("Plaintext is required.", nameof(plaintext));
        }

        ArgumentException.ThrowIfNullOrEmpty(associatedData);
        var output = new byte[DataOffset + NonceSize + plaintext.Length + TagSize];
        var dataKey = RandomNumberGenerator.GetBytes(KeySize);
        try
        {
            WrapKey(output, dataKey, CurrentKeyVersion, associatedData);

            var nonce = output.AsSpan(DataOffset, NonceSize);
            RandomNumberGenerator.Fill(nonce);
            var body = output.AsSpan(DataOffset + NonceSize, plaintext.Length);
            var tag = output.AsSpan(DataOffset + NonceSize + plaintext.Length, TagSize);
            using var aes = new AesGcm(dataKey, TagSize);
            aes.Encrypt(nonce, plaintext, body, tag, Encoding.UTF8.GetBytes(associatedData));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }

        return new EncryptedSecret(output, CurrentKeyVersion);
    }

    /// <summary>Decrypts an envelope.</summary>
    /// <param name="secret">Stored envelope.</param>
    /// <param name="associatedData">Context supplied at encryption time.</param>
    /// <returns>The plaintext secret. Callers should zero it after use.</returns>
    public byte[] Decrypt(EncryptedSecret secret, string associatedData)
    {
        ArgumentException.ThrowIfNullOrEmpty(associatedData);
        var dataKey = UnwrapKey(secret, associatedData);
        try
        {
            var input = secret.Ciphertext.AsSpan();
            var length = input.Length - DataOffset - NonceSize - TagSize;
            var plaintext = new byte[length];
            using var aes = new AesGcm(dataKey, TagSize);
            aes.Decrypt(
                input.Slice(DataOffset, NonceSize),
                input.Slice(DataOffset + NonceSize, length),
                input.Slice(DataOffset + NonceSize + length, TagSize),
                plaintext,
                Encoding.UTF8.GetBytes(associatedData));
            return plaintext;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    /// <summary>Re-wraps an envelope under the current key version without changing the payload.</summary>
    /// <param name="secret">Stored envelope.</param>
    /// <param name="associatedData">Context supplied at encryption time.</param>
    /// <returns>An envelope wrapped by the current key version.</returns>
    public EncryptedSecret Rewrap(EncryptedSecret secret, string associatedData)
    {
        ArgumentException.ThrowIfNullOrEmpty(associatedData);
        var dataKey = UnwrapKey(secret, associatedData);
        try
        {
            var output = (byte[])secret.Ciphertext.Clone();
            WrapKey(output, dataKey, CurrentKeyVersion, associatedData);
            return new EncryptedSecret(output, CurrentKeyVersion);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    /// <summary>Hashes a one-time code with a fresh salt and the server pepper.</summary>
    /// <param name="code">Normalized code.</param>
    /// <param name="context">Context that binds the hash to its challenge or owner.</param>
    /// <returns>The digest and salt.</returns>
    public SaltedHash HashSecret(string code, string context)
    {
        ArgumentException.ThrowIfNullOrEmpty(code);
        ArgumentException.ThrowIfNullOrEmpty(context);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        return new SaltedHash(ComputeHash(code, salt, context), salt);
    }

    /// <summary>Checks a one-time code against a stored salted hash in constant time.</summary>
    /// <param name="code">Normalized candidate code.</param>
    /// <param name="stored">Stored digest and salt.</param>
    /// <param name="context">Context supplied when the hash was created.</param>
    /// <returns><see langword="true"/> when the code matches.</returns>
    public bool VerifySecret(string? code, SaltedHash stored, string context)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentException.ThrowIfNullOrEmpty(context);
        if (string.IsNullOrEmpty(code) || stored.Salt.Length != SaltSize || stored.Hash.Length != KeySize)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(ComputeHash(code, stored.Salt, context), stored.Hash);
    }

    private byte[] ComputeHash(string code, byte[] salt, string context)
    {
        var contextBytes = Encoding.UTF8.GetBytes(context);
        var codeBytes = Encoding.UTF8.GetBytes(code);
        var buffer = new byte[salt.Length + sizeof(int) + contextBytes.Length + codeBytes.Length];
        salt.CopyTo(buffer, 0);
        BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(salt.Length), contextBytes.Length);
        contextBytes.CopyTo(buffer, salt.Length + sizeof(int));
        codeBytes.CopyTo(buffer, salt.Length + sizeof(int) + contextBytes.Length);
        try
        {
            return HMACSHA256.HashData(_hashKey, buffer);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            CryptographicOperations.ZeroMemory(codeBytes);
        }
    }

    private void WrapKey(Span<byte> output, byte[] dataKey, int keyVersion, string associatedData)
    {
        output[0] = FormatVersion;
        BinaryPrimitives.WriteInt32BigEndian(output[1..HeaderSize], keyVersion);
        var nonce = output.Slice(HeaderSize, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_keys[keyVersion], TagSize);
        aes.Encrypt(
            nonce,
            dataKey,
            output.Slice(HeaderSize + NonceSize, KeySize),
            output.Slice(HeaderSize + NonceSize + KeySize, TagSize),
            WrapAad(output[..HeaderSize], associatedData));
    }

    private byte[] UnwrapKey(EncryptedSecret secret, string associatedData)
    {
        ArgumentNullException.ThrowIfNull(secret);
        var input = secret.Ciphertext.AsSpan();
        if (input.Length <= DataOffset + NonceSize + TagSize || input[0] != FormatVersion)
        {
            throw new CryptographicException("Invalid MFA secret envelope.");
        }

        var keyVersion = BinaryPrimitives.ReadInt32BigEndian(input[1..HeaderSize]);
        if (keyVersion != secret.KeyVersion)
        {
            throw new CryptographicException("MFA secret envelope key version mismatch.");
        }

        if (!_keys.TryGetValue(keyVersion, out var kek))
        {
            throw new CryptographicException($"MFA encryption key version {keyVersion} is not configured.");
        }

        var dataKey = new byte[KeySize];
        using var aes = new AesGcm(kek, TagSize);
        aes.Decrypt(
            input.Slice(HeaderSize, NonceSize),
            input.Slice(HeaderSize + NonceSize, KeySize),
            input.Slice(HeaderSize + NonceSize + KeySize, TagSize),
            dataKey,
            WrapAad(input[..HeaderSize], associatedData));
        return dataKey;
    }

    private static byte[] WrapAad(ReadOnlySpan<byte> header, string associatedData)
    {
        var context = Encoding.UTF8.GetBytes(associatedData);
        var aad = new byte[header.Length + context.Length];
        header.CopyTo(aad);
        context.CopyTo(aad, header.Length);
        return aad;
    }

    private static byte[] DecodeKey(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"{name} is not configured.");
        }

        byte[] key;
        try
        {
            key = Convert.FromBase64String(value);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException($"{name} must be a Base64-encoded 32-byte key.", ex);
        }

        if (key.Length != KeySize)
        {
            throw new InvalidOperationException($"{name} must be a Base64-encoded 32-byte key.");
        }

        return key;
    }
}

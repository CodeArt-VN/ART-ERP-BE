using System.Security.Cryptography;

namespace CA.Identity.Infrastructure;

/// <summary>
/// Verifies ASP.NET Identity v2/v3 hashes used by ART-DMS and writes Identity v3 hashes.
/// </summary>
public static class PasswordHasher
{
    private const int V3Iterations = 100_000;
    private const int SaltSize = 16;
    private const int SubkeySize = 32;

    /// <summary>Hashes a password in the Identity v3 format.</summary>
    /// <param name="password">Plain-text password.</param>
    /// <returns>The Base64-encoded hash.</returns>
    public static string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var subkey = Rfc2898DeriveBytes.Pbkdf2(password, salt, V3Iterations, HashAlgorithmName.SHA256, SubkeySize);

        var output = new byte[13 + salt.Length + subkey.Length];
        output[0] = 0x01;
        WriteNetworkByteOrder(output, 1, (uint)KeyDerivationPrf.HMACSHA256);
        WriteNetworkByteOrder(output, 5, (uint)V3Iterations);
        WriteNetworkByteOrder(output, 9, (uint)salt.Length);
        Buffer.BlockCopy(salt, 0, output, 13, salt.Length);
        Buffer.BlockCopy(subkey, 0, output, 13 + salt.Length, subkey.Length);
        return Convert.ToBase64String(output);
    }

    /// <summary>Checks a password against a stored Identity v2 or v3 hash.</summary>
    /// <param name="password">Plain-text password.</param>
    /// <param name="hashedPassword">Stored Base64-encoded hash.</param>
    /// <returns><see langword="true"/> when the password matches.</returns>
    public static bool Verify(string password, string? hashedPassword)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(hashedPassword))
        {
            return false;
        }

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(hashedPassword);
        }
        catch (FormatException)
        {
            return false;
        }

        if (decoded.Length == 0)
        {
            return false;
        }

        return decoded[0] switch
        {
            0x00 => VerifyV2(password, decoded),
            0x01 => VerifyV3(password, decoded),
            _ => false
        };
    }

    private static bool VerifyV2(string password, byte[] decoded)
    {
        if (decoded.Length != 49)
        {
            return false;
        }

        var salt = decoded.AsSpan(1, 16).ToArray();
        var expected = decoded.AsSpan(17, 32).ToArray();
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, 1000, HashAlgorithmName.SHA1, 32);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    private static bool VerifyV3(string password, byte[] decoded)
    {
        if (decoded.Length < 13)
        {
            return false;
        }

        var prf = (KeyDerivationPrf)ReadNetworkByteOrder(decoded, 1);
        var iterations = (int)ReadNetworkByteOrder(decoded, 5);
        var saltSize = (int)ReadNetworkByteOrder(decoded, 9);
        if (iterations <= 0 || saltSize < 8 || saltSize > decoded.Length - 13)
        {
            return false;
        }

        var algorithm = prf switch
        {
            KeyDerivationPrf.HMACSHA1 => HashAlgorithmName.SHA1,
            KeyDerivationPrf.HMACSHA256 => HashAlgorithmName.SHA256,
            KeyDerivationPrf.HMACSHA512 => HashAlgorithmName.SHA512,
            _ => default
        };
        if (algorithm == default)
        {
            return false;
        }

        var salt = decoded.AsSpan(13, saltSize).ToArray();
        var expected = decoded.AsSpan(13 + saltSize).ToArray();
        if (expected.Length == 0)
        {
            return false;
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, algorithm, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    private static void WriteNetworkByteOrder(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static uint ReadNetworkByteOrder(byte[] buffer, int offset) =>
        ((uint)buffer[offset] << 24)
        | ((uint)buffer[offset + 1] << 16)
        | ((uint)buffer[offset + 2] << 8)
        | buffer[offset + 3];

    private enum KeyDerivationPrf
    {
        HMACSHA1 = 0,
        HMACSHA256 = 1,
        HMACSHA512 = 2
    }
}

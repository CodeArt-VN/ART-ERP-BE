using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CA.Identity.Infrastructure;

/// <summary>HMAC algorithm used by a TOTP factor.</summary>
public enum TotpAlgorithm
{
    /// <summary>HMAC-SHA1, the default supported by authenticator apps.</summary>
    SHA1,

    /// <summary>HMAC-SHA256.</summary>
    SHA256,

    /// <summary>HMAC-SHA512.</summary>
    SHA512
}

/// <summary>RFC 6238 time-based one-time password generation and verification.</summary>
public static class TotpHelper
{
    /// <summary>Default number of digits.</summary>
    public const int DefaultDigits = 6;

    /// <summary>Default time step in seconds.</summary>
    public const int DefaultPeriodSeconds = 30;

    /// <summary>Number of time steps accepted on each side of the current step.</summary>
    public const int GraceSteps = 1;

    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private static readonly int[] Moduli = [1, 10, 100, 1_000, 10_000, 100_000, 1_000_000, 10_000_000, 100_000_000];

    /// <summary>Generates a random TOTP secret sized for the algorithm.</summary>
    /// <param name="algorithm">HMAC algorithm of the factor.</param>
    /// <returns>The raw secret bytes.</returns>
    public static byte[] GenerateSecret(TotpAlgorithm algorithm = TotpAlgorithm.SHA1)
        => RandomNumberGenerator.GetBytes(algorithm switch
        {
            TotpAlgorithm.SHA1 => 20,
            TotpAlgorithm.SHA256 => 32,
            TotpAlgorithm.SHA512 => 64,
            _ => throw new ArgumentOutOfRangeException(nameof(algorithm))
        });

    /// <summary>Returns the time step that contains <paramref name="time"/>.</summary>
    /// <param name="time">Point in time.</param>
    /// <param name="periodSeconds">Length of one time step.</param>
    /// <returns>The time step counter.</returns>
    public static long GetTimeStep(DateTimeOffset time, int periodSeconds = DefaultPeriodSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(periodSeconds);
        var seconds = time.ToUnixTimeSeconds();
        ArgumentOutOfRangeException.ThrowIfNegative(seconds, nameof(time));
        return seconds / periodSeconds;
    }

    /// <summary>Computes the code for a time step.</summary>
    /// <param name="secret">Raw TOTP secret.</param>
    /// <param name="timeStep">Time step counter.</param>
    /// <param name="digits">Number of digits, from 6 to 8.</param>
    /// <param name="algorithm">HMAC algorithm.</param>
    /// <returns>The zero-padded code.</returns>
    public static string ComputeCode(
        ReadOnlySpan<byte> secret,
        long timeStep,
        int digits = DefaultDigits,
        TotpAlgorithm algorithm = TotpAlgorithm.SHA1)
    {
        if (secret.IsEmpty)
        {
            throw new ArgumentException("Secret is required.", nameof(secret));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(timeStep);
        ValidateDigits(digits);

        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, timeStep);
        Span<byte> hash = stackalloc byte[64];
        var length = algorithm switch
        {
            TotpAlgorithm.SHA1 => HMACSHA1.HashData(secret, counter, hash),
            TotpAlgorithm.SHA256 => HMACSHA256.HashData(secret, counter, hash),
            TotpAlgorithm.SHA512 => HMACSHA512.HashData(secret, counter, hash),
            _ => throw new ArgumentOutOfRangeException(nameof(algorithm))
        };

        var offset = hash[length - 1] & 0x0F;
        var binary = BinaryPrimitives.ReadInt32BigEndian(hash.Slice(offset, 4)) & 0x7FFFFFFF;
        CryptographicOperations.ZeroMemory(hash);
        return (binary % Moduli[digits]).ToString("D" + digits, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Verifies a code within the ±1 step grace window. Steps at or before
    /// <paramref name="lastUsedTimeStep"/> are rejected to prevent replay.
    /// </summary>
    /// <param name="secret">Raw TOTP secret.</param>
    /// <param name="code">Code entered by the user.</param>
    /// <param name="now">Current time.</param>
    /// <param name="lastUsedTimeStep">Last accepted time step of the factor, if any.</param>
    /// <param name="matchedTimeStep">The accepted time step, which the caller must persist atomically.</param>
    /// <param name="digits">Number of digits, from 6 to 8.</param>
    /// <param name="periodSeconds">Length of one time step.</param>
    /// <param name="algorithm">HMAC algorithm.</param>
    /// <returns><see langword="true"/> when the code is valid and unused.</returns>
    public static bool Verify(
        ReadOnlySpan<byte> secret,
        string? code,
        DateTimeOffset now,
        long? lastUsedTimeStep,
        out long matchedTimeStep,
        int digits = DefaultDigits,
        int periodSeconds = DefaultPeriodSeconds,
        TotpAlgorithm algorithm = TotpAlgorithm.SHA1)
    {
        matchedTimeStep = -1;
        ValidateDigits(digits);
        if (code is null || code.Length != digits || !code.All(char.IsAsciiDigit))
        {
            return false;
        }

        var candidate = Encoding.ASCII.GetBytes(code);
        var current = GetTimeStep(now, periodSeconds);
        for (var step = Math.Max(0, current - GraceSteps); step <= current + GraceSteps; step++)
        {
            var expected = Encoding.ASCII.GetBytes(ComputeCode(secret, step, digits, algorithm));
            var equal = CryptographicOperations.FixedTimeEquals(candidate, expected);
            if (equal && matchedTimeStep < 0 && (lastUsedTimeStep is null || step > lastUsedTimeStep.Value))
            {
                matchedTimeStep = step;
            }
        }

        return matchedTimeStep >= 0;
    }

    /// <summary>Encodes bytes as unpadded RFC 4648 Base32.</summary>
    /// <param name="data">Bytes to encode.</param>
    /// <returns>The Base32 string.</returns>
    public static string ToBase32(ReadOnlySpan<byte> data)
    {
        var builder = new StringBuilder((data.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                builder.Append(Base32Alphabet[(buffer >> bits) & 0x1F]);
            }

            buffer &= (1 << bits) - 1;
        }

        if (bits > 0)
        {
            builder.Append(Base32Alphabet[(buffer << (5 - bits)) & 0x1F]);
        }

        return builder.ToString();
    }

    /// <summary>Decodes an RFC 4648 Base32 string.</summary>
    /// <param name="value">Base32 string; padding, spaces, and hyphens are ignored.</param>
    /// <returns>The decoded bytes.</returns>
    public static byte[] FromBase32(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var output = new List<byte>(value.Length * 5 / 8);
        var buffer = 0;
        var bits = 0;
        foreach (var raw in value)
        {
            if (raw is ' ' or '-' or '=')
            {
                continue;
            }

            var index = Base32Alphabet.IndexOf(char.ToUpperInvariant(raw));
            if (index < 0)
            {
                throw new FormatException("Invalid Base32 character.");
            }

            buffer = (buffer << 5) | index;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                output.Add((byte)(buffer >> bits));
                buffer &= (1 << bits) - 1;
            }
        }

        return [.. output];
    }

    /// <summary>Builds the <c>otpauth://</c> URI shown as a QR code during enrollment.</summary>
    /// <param name="secret">Raw TOTP secret.</param>
    /// <param name="issuer">Issuer label shown in the authenticator app.</param>
    /// <param name="accountName">Account label shown in the authenticator app.</param>
    /// <param name="digits">Number of digits, from 6 to 8.</param>
    /// <param name="periodSeconds">Length of one time step.</param>
    /// <param name="algorithm">HMAC algorithm.</param>
    /// <returns>The provisioning URI.</returns>
    public static string BuildOtpAuthUri(
        ReadOnlySpan<byte> secret,
        string issuer,
        string accountName,
        int digits = DefaultDigits,
        int periodSeconds = DefaultPeriodSeconds,
        TotpAlgorithm algorithm = TotpAlgorithm.SHA1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(issuer);
        ArgumentException.ThrowIfNullOrWhiteSpace(accountName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(periodSeconds);
        ValidateDigits(digits);

        var escapedIssuer = Uri.EscapeDataString(issuer);
        var escapedAccount = Uri.EscapeDataString(accountName);
        return $"otpauth://totp/{escapedIssuer}:{escapedAccount}?secret={ToBase32(secret)}&issuer={escapedIssuer}"
            + $"&algorithm={algorithm}&digits={digits}&period={periodSeconds}";
    }

    private static void ValidateDigits(int digits)
    {
        if (digits is < 6 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(digits), "TOTP digits must be between 6 and 8.");
        }
    }
}

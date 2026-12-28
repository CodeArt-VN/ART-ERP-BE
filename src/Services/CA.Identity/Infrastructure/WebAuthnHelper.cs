using System.Buffers.Binary;
using System.Buffers.Text;
using System.Formats.Cbor;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CA.Identity.Infrastructure;

/// <summary>WebAuthn relying party allowed for a tenant.</summary>
/// <param name="RpId">Relying party identifier.</param>
/// <param name="Origins">Allowed origins.</param>
public sealed record WebAuthnRelyingParty(string RpId, IReadOnlyList<string> Origins);

/// <summary>Credential verified during registration.</summary>
/// <param name="CredentialId">Credential identifier.</param>
/// <param name="PublicKey">COSE-encoded public key.</param>
/// <param name="Algorithm">COSE algorithm identifier.</param>
/// <param name="SignCount">Initial signature counter.</param>
/// <param name="AaGuid">Authenticator model identifier.</param>
/// <param name="IsBackupEligible">Whether the credential may be backed up.</param>
/// <param name="IsBackedUp">Whether the credential is backed up.</param>
public sealed record WebAuthnCredential(
    byte[] CredentialId,
    byte[] PublicKey,
    int Algorithm,
    long SignCount,
    Guid AaGuid,
    bool IsBackupEligible,
    bool IsBackedUp);

/// <summary>Result of a verified assertion.</summary>
/// <param name="SignCount">New signature counter.</param>
/// <param name="UserVerified">Whether the authenticator verified the user.</param>
/// <param name="IsBackedUp">Whether the credential is backed up.</param>
public sealed record WebAuthnAssertionResult(long SignCount, bool UserVerified, bool IsBackedUp);

/// <summary>Raised when a WebAuthn response fails verification.</summary>
public sealed class WebAuthnException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">Reason for the failure.</param>
    public WebAuthnException(string message) : base(message)
    {
    }
}

/// <summary>FIDO2/WebAuthn registration and assertion verification against a per-tenant allowlist.</summary>
public sealed class WebAuthnHelper
{
    /// <summary>COSE identifier of ES256.</summary>
    public const int Es256 = -7;

    /// <summary>COSE identifier of RS256.</summary>
    public const int Rs256 = -257;

    private const byte FlagUserPresent = 0x01;
    private const byte FlagUserVerified = 0x04;
    private const byte FlagBackupEligible = 0x08;
    private const byte FlagBackedUp = 0x10;
    private const byte FlagAttested = 0x40;
    private const byte FlagExtensions = 0x80;
    private const int MaxPayload = 16 * 1024;

    private readonly Dictionary<string, WebAuthnRelyingParty> _tenants = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Loads the tenant allowlist from <c>Mfa:WebAuthn</c>.</summary>
    /// <param name="configuration">Application configuration.</param>
    public WebAuthnHelper(IConfiguration configuration)
    {
        var section = configuration.GetSection("Mfa:WebAuthn");
        RpName = section["RpName"] is { Length: > 0 } name ? name : "ART-ERP";
        RequireUserVerification = section.GetValue("RequireUserVerification", true);

        foreach (var entry in section.GetSection("Tenants").GetChildren())
        {
            var tenantId = entry["TenantId"]?.Trim();
            var rpId = entry["RpId"]?.Trim().ToLowerInvariant();
            var origins = entry.GetSection("Origins").Get<string[]>() ?? [];
            if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(rpId) || origins.Length == 0)
            {
                throw new InvalidOperationException("Each Mfa:WebAuthn:Tenants entry needs TenantId, RpId, and Origins.");
            }

            var normalized = origins.Select(o => NormalizeOrigin(o, rpId)).Distinct(StringComparer.Ordinal).ToArray();
            if (!_tenants.TryAdd(tenantId, new WebAuthnRelyingParty(rpId, normalized)))
            {
                throw new InvalidOperationException($"Duplicate Mfa:WebAuthn entry for tenant '{tenantId}'.");
            }
        }
    }

    /// <summary>Display name of the relying party.</summary>
    public string RpName { get; }

    /// <summary>Whether authenticators must verify the user.</summary>
    public bool RequireUserVerification { get; }

    /// <summary>Returns the relying party allowed for a tenant.</summary>
    /// <param name="tenantId">Tenant identifier.</param>
    /// <returns>The relying party, or <see langword="null"/> when the tenant has no allowlist.</returns>
    public WebAuthnRelyingParty? GetRelyingParty(string tenantId)
        => _tenants.GetValueOrDefault(tenantId.Trim());

    /// <summary>Starts a ceremony for an origin on the tenant allowlist.</summary>
    /// <param name="tenantId">Tenant identifier.</param>
    /// <param name="origin">Origin of the calling client.</param>
    /// <param name="userHandle">User handle for registration.</param>
    /// <returns>The ceremony state, or <see langword="null"/> when the origin is not allowed.</returns>
    public WebAuthnCeremony? Begin(string tenantId, string? origin, byte[]? userHandle = null)
    {
        var rp = GetRelyingParty(tenantId);
        if (rp is null || string.IsNullOrWhiteSpace(origin))
        {
            return null;
        }

        var candidate = origin.Trim().TrimEnd('/');
        var allowed = rp.Origins.FirstOrDefault(o => string.Equals(o, candidate, StringComparison.OrdinalIgnoreCase));
        return allowed is null
            ? null
            : new WebAuthnCeremony(RandomNumberGenerator.GetBytes(32), rp.RpId, allowed, userHandle);
    }

    /// <summary>Verifies a registration response.</summary>
    /// <param name="tenantId">Tenant identifier.</param>
    /// <param name="ceremony">Ceremony state from <see cref="Begin"/>.</param>
    /// <param name="clientDataJson">Base64Url client data.</param>
    /// <param name="attestationObject">Base64Url attestation object.</param>
    /// <returns>The verified credential.</returns>
    public WebAuthnCredential FinishRegistration(string tenantId, WebAuthnCeremony ceremony, string clientDataJson, string attestationObject)
        => Guard(() =>
        {
            EnsureAllowed(tenantId, ceremony);
            var clientData = Decode(clientDataJson);
            VerifyClientData(clientData, "webauthn.create", ceremony);

            var reader = new CborReader(Decode(attestationObject), CborConformanceMode.Lax);
            var count = reader.ReadStartMap() ?? throw new WebAuthnException("Invalid attestation object.");
            string? format = null;
            byte[]? authData = null;
            byte[]? statement = null;
            for (var i = 0; i < count; i++)
            {
                switch (reader.ReadTextString())
                {
                    case "fmt":
                        format = reader.ReadTextString();
                        break;
                    case "authData":
                        authData = reader.ReadByteString();
                        break;
                    case "attStmt":
                        statement = reader.ReadEncodedValue().ToArray();
                        break;
                    default:
                        reader.SkipValue();
                        break;
                }
            }

            reader.ReadEndMap();
            if (reader.BytesRemaining != 0 || format is null || authData is null || statement is null)
            {
                throw new WebAuthnException("Invalid attestation object.");
            }

            var data = ParseAuthenticatorData(authData, ceremony.RpId);
            if ((data.Flags & FlagAttested) == 0)
            {
                throw new WebAuthnException("Attested credential data is missing.");
            }

            var span = authData.AsSpan(37);
            if (span.Length < 18)
            {
                throw new WebAuthnException("Invalid attested credential data.");
            }

            var aaGuid = new Guid(span[..16], bigEndian: true);
            var idLength = BinaryPrimitives.ReadUInt16BigEndian(span[16..18]);
            if (idLength is 0 or > 1023 || span.Length < 18 + idLength)
            {
                throw new WebAuthnException("Invalid credential identifier.");
            }

            var credentialId = span.Slice(18, idLength).ToArray();
            var rest = authData.AsMemory(37 + 18 + idLength);
            var keyReader = new CborReader(rest, CborConformanceMode.Lax);
            var publicKey = keyReader.ReadEncodedValue().ToArray();
            VerifyExtensions(authData.AsMemory(authData.Length - keyReader.BytesRemaining), data.Flags);

            var algorithm = ReadAlgorithm(publicKey);
            using (var key = ImportKey(publicKey, algorithm))
            {
                VerifyAttestation(format, statement, authData, clientData, key, algorithm);
            }

            return new WebAuthnCredential(
                credentialId,
                publicKey,
                algorithm,
                data.SignCount,
                aaGuid,
                (data.Flags & FlagBackupEligible) != 0,
                (data.Flags & FlagBackedUp) != 0);
        });

    /// <summary>Verifies an authentication assertion and its signature counter.</summary>
    /// <param name="tenantId">Tenant identifier.</param>
    /// <param name="ceremony">Ceremony state from <see cref="Begin"/>.</param>
    /// <param name="clientDataJson">Base64Url client data.</param>
    /// <param name="authenticatorData">Base64Url authenticator data.</param>
    /// <param name="signature">Base64Url signature.</param>
    /// <param name="publicKey">Stored COSE public key.</param>
    /// <param name="algorithm">Stored COSE algorithm.</param>
    /// <param name="storedSignCount">Stored signature counter.</param>
    /// <param name="backupEligible">Stored backup eligibility.</param>
    /// <returns>The verified assertion result.</returns>
    public WebAuthnAssertionResult FinishAssertion(
        string tenantId,
        WebAuthnCeremony ceremony,
        string clientDataJson,
        string authenticatorData,
        string signature,
        byte[] publicKey,
        int algorithm,
        long storedSignCount,
        bool? backupEligible)
        => Guard(() =>
        {
            EnsureAllowed(tenantId, ceremony);
            var clientData = Decode(clientDataJson);
            VerifyClientData(clientData, "webauthn.get", ceremony);

            var authData = Decode(authenticatorData);
            var data = ParseAuthenticatorData(authData, ceremony.RpId);
            if ((data.Flags & FlagAttested) != 0)
            {
                throw new WebAuthnException("Assertion must not contain attested credential data.");
            }

            VerifyExtensions(authData.AsMemory(37), data.Flags);
            if (backupEligible is { } eligible && eligible != ((data.Flags & FlagBackupEligible) != 0))
            {
                throw new WebAuthnException("Backup eligibility changed.");
            }

            using var key = ImportKey(publicKey, algorithm);
            if (!VerifySignature(key, SignedData(authData, clientData), Decode(signature)))
            {
                throw new WebAuthnException("Invalid assertion signature.");
            }

            // Synced passkeys keep the counter at zero; otherwise it must strictly increase.
            if ((data.SignCount != 0 || storedSignCount != 0) && data.SignCount <= storedSignCount)
            {
                throw new WebAuthnException("Signature counter did not increase.");
            }

            return new WebAuthnAssertionResult(
                data.SignCount,
                (data.Flags & FlagUserVerified) != 0,
                (data.Flags & FlagBackedUp) != 0);
        });

    /// <summary>Encodes bytes as Base64Url.</summary>
    /// <param name="value">Bytes to encode.</param>
    /// <returns>The encoded string.</returns>
    public static string Encode(byte[] value) => Base64Url.EncodeToString(value);

    /// <summary>Decodes a Base64Url WebAuthn field.</summary>
    /// <param name="value">Encoded value.</param>
    /// <returns>The decoded bytes.</returns>
    public static byte[] Decode(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxPayload * 2)
        {
            throw new WebAuthnException("Invalid WebAuthn payload.");
        }

        try
        {
            var bytes = Base64Url.DecodeFromChars(value);
            return bytes.Length is > 0 and <= MaxPayload ? bytes : throw new WebAuthnException("Invalid WebAuthn payload.");
        }
        catch (FormatException)
        {
            throw new WebAuthnException("Invalid WebAuthn payload.");
        }
    }

    private void EnsureAllowed(string tenantId, WebAuthnCeremony ceremony)
    {
        var rp = GetRelyingParty(tenantId);
        if (rp is null || rp.RpId != ceremony.RpId || !rp.Origins.Contains(ceremony.Origin, StringComparer.Ordinal))
        {
            throw new WebAuthnException("Relying party or origin is not allowed for this tenant.");
        }
    }

    private static void VerifyClientData(byte[] clientData, string type, WebAuthnCeremony ceremony)
    {
        using var document = JsonDocument.Parse(clientData);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || ReadString(root, "type") != type
            || ReadString(root, "origin") != ceremony.Origin)
        {
            throw new WebAuthnException("Invalid client data.");
        }

        if (root.TryGetProperty("crossOrigin", out var cross) && cross.ValueKind == JsonValueKind.True)
        {
            throw new WebAuthnException("Cross-origin ceremonies are not allowed.");
        }

        var challenge = Decode(ReadString(root, "challenge"));
        if (!CryptographicOperations.FixedTimeEquals(challenge, ceremony.Challenge))
        {
            throw new WebAuthnException("Challenge mismatch.");
        }
    }

    private (byte Flags, long SignCount) ParseAuthenticatorData(byte[] authData, string rpId)
    {
        if (authData.Length < 37)
        {
            throw new WebAuthnException("Invalid authenticator data.");
        }

        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(rpId));
        if (!CryptographicOperations.FixedTimeEquals(authData.AsSpan(0, 32), expected))
        {
            throw new WebAuthnException("Relying party mismatch.");
        }

        var flags = authData[32];
        if ((flags & FlagUserPresent) == 0)
        {
            throw new WebAuthnException("User presence is required.");
        }

        if (RequireUserVerification && (flags & FlagUserVerified) == 0)
        {
            throw new WebAuthnException("User verification is required.");
        }

        if ((flags & FlagBackedUp) != 0 && (flags & FlagBackupEligible) == 0)
        {
            throw new WebAuthnException("Invalid backup flags.");
        }

        return (flags, BinaryPrimitives.ReadUInt32BigEndian(authData.AsSpan(33, 4)));
    }

    private static void VerifyExtensions(ReadOnlyMemory<byte> remaining, byte flags)
    {
        if ((flags & FlagExtensions) == 0)
        {
            if (!remaining.IsEmpty)
            {
                throw new WebAuthnException("Unexpected authenticator data.");
            }

            return;
        }

        var reader = new CborReader(remaining, CborConformanceMode.Lax);
        if (reader.PeekState() != CborReaderState.StartMap)
        {
            throw new WebAuthnException("Invalid authenticator extensions.");
        }

        reader.SkipValue();
        if (reader.BytesRemaining != 0)
        {
            throw new WebAuthnException("Unexpected authenticator data.");
        }
    }

    private static void VerifyAttestation(string format, byte[] statement, byte[] authData, byte[] clientData, AsymmetricAlgorithm key, int algorithm)
    {
        var reader = new CborReader(statement, CborConformanceMode.Lax);
        var count = reader.ReadStartMap() ?? throw new WebAuthnException("Invalid attestation statement.");
        if (format == "none")
        {
            if (count != 0)
            {
                throw new WebAuthnException("Invalid attestation statement.");
            }

            return;
        }

        if (format != "packed")
        {
            throw new WebAuthnException("Unsupported attestation format.");
        }

        int? alg = null;
        byte[]? sig = null;
        for (var i = 0; i < count; i++)
        {
            switch (reader.ReadTextString())
            {
                case "alg":
                    alg = reader.ReadInt32();
                    break;
                case "sig":
                    sig = reader.ReadByteString();
                    break;
                default:
                    throw new WebAuthnException("Only self attestation is supported.");
            }
        }

        if (alg != algorithm || sig is null || !VerifySignature(key, SignedData(authData, clientData), sig))
        {
            throw new WebAuthnException("Invalid attestation signature.");
        }
    }

    private static Dictionary<int, object> ReadCoseKey(byte[] cose)
    {
        var reader = new CborReader(cose, CborConformanceMode.Lax);
        var count = reader.ReadStartMap() ?? throw new WebAuthnException("Invalid public key.");
        var values = new Dictionary<int, object>();
        for (var i = 0; i < count; i++)
        {
            var label = reader.ReadInt32();
            object value = reader.PeekState() switch
            {
                CborReaderState.ByteString => reader.ReadByteString(),
                CborReaderState.UnsignedInteger or CborReaderState.NegativeInteger => reader.ReadInt32(),
                _ => throw new WebAuthnException("Invalid public key.")
            };
            if (!values.TryAdd(label, value))
            {
                throw new WebAuthnException("Invalid public key.");
            }
        }

        reader.ReadEndMap();
        return reader.BytesRemaining == 0 ? values : throw new WebAuthnException("Invalid public key.");
    }

    private static int ReadAlgorithm(byte[] cose)
        => ReadCoseKey(cose).GetValueOrDefault(3) is int alg and (Es256 or Rs256)
            ? alg
            : throw new WebAuthnException("Unsupported public key algorithm.");

    private static AsymmetricAlgorithm ImportKey(byte[] cose, int algorithm)
    {
        var values = ReadCoseKey(cose);
        if (values.GetValueOrDefault(3) is not int alg || alg != algorithm)
        {
            throw new WebAuthnException("Public key algorithm mismatch.");
        }

        if (algorithm == Es256
            && values.GetValueOrDefault(1) is 2
            && values.GetValueOrDefault(-1) is 1
            && values.GetValueOrDefault(-2) is byte[] { Length: 32 } x
            && values.GetValueOrDefault(-3) is byte[] { Length: 32 } y)
        {
            return ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = x, Y = y } });
        }

        if (algorithm == Rs256
            && values.GetValueOrDefault(1) is 3
            && values.GetValueOrDefault(-1) is byte[] { Length: >= 256 and <= 1024 } n
            && values.GetValueOrDefault(-2) is byte[] { Length: > 0 and <= 8 } e)
        {
            return RSA.Create(new RSAParameters { Modulus = n, Exponent = e });
        }

        throw new WebAuthnException("Invalid public key.");
    }

    private static bool VerifySignature(AsymmetricAlgorithm key, byte[] data, byte[] signature) => key switch
    {
        ECDsa ecdsa => ecdsa.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence),
        RSA rsa => rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
        _ => false
    };

    private static byte[] SignedData(byte[] authData, byte[] clientData)
    {
        var signed = new byte[authData.Length + 32];
        authData.CopyTo(signed, 0);
        SHA256.HashData(clientData, signed.AsSpan(authData.Length));
        return signed;
    }

    private static string? ReadString(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static T Guard<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (ex is CborContentException or InvalidOperationException or JsonException
                                       or CryptographicException or FormatException or OverflowException
                                       or ArgumentException or PlatformNotSupportedException)
        {
            throw new WebAuthnException("Malformed WebAuthn response.");
        }
    }

    private static string NormalizeOrigin(string origin, string rpId)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || uri.AbsolutePath != "/"
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new InvalidOperationException($"Invalid WebAuthn origin '{origin}'.");
        }

        var host = uri.IdnHost.ToLowerInvariant();
        var secure = uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && host == "localhost");
        if (!secure || (host != rpId && !host.EndsWith("." + rpId, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"WebAuthn origin '{origin}' is not valid for rpId '{rpId}'.");
        }

        return uri.IsDefaultPort ? $"{uri.Scheme}://{host}" : $"{uri.Scheme}://{host}:{uri.Port}";
    }
}

using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CA.Identity.Infrastructure;

/// <summary>Push notification provider.</summary>
public enum PushProvider
{
    /// <summary>Apple Push Notification service.</summary>
    APNs,

    /// <summary>Firebase Cloud Messaging.</summary>
    FCM
}

/// <summary>Push approval request sent to a bound device.</summary>
/// <param name="TenantId">Tenant of the user.</param>
/// <param name="Provider">Push provider.</param>
/// <param name="DeviceToken">Provider device token.</param>
/// <param name="Reference">Push reference used to answer.</param>
/// <param name="Choices">Numbers offered for number matching.</param>
/// <param name="ExpiresAt">Expiry time of the request.</param>
public sealed record PushMessage(
    string TenantId,
    PushProvider Provider,
    string DeviceToken,
    string Reference,
    IReadOnlyList<string> Choices,
    DateTimeOffset ExpiresAt)
{
    /// <summary>Describes the message without revealing the device token.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"PushMessage {{ Provider = {Provider}, ExpiresAt = {ExpiresAt:O} }}";
}

/// <summary>Delivers push approval requests for one provider.</summary>
public interface IPushSender
{
    /// <summary>Provider served by this sender.</summary>
    PushProvider Provider { get; }

    /// <summary>Sends an approval request.</summary>
    /// <param name="message">Message to send.</param>
    /// <param name="cancellationToken">Cancels the delivery.</param>
    /// <returns>A task that completes when the provider accepted the message.</returns>
    Task SendAsync(PushMessage message, CancellationToken cancellationToken = default);
}

/// <summary>APNs sender using token-based authentication from <c>Mfa:Push:Apns</c>.</summary>
public sealed class ApnsPushSender : IPushSender, IDisposable
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ECDsa _key;
    private readonly string _keyId;
    private readonly string _teamId;
    private readonly string _bundleId;
    private readonly string _host;
    private readonly Lock _gate = new();
    private string? _token;
    private DateTimeOffset _tokenIssuedAt;

    /// <summary>Creates the APNs sender.</summary>
    /// <param name="httpClientFactory">HTTP client factory.</param>
    /// <param name="configuration">Configuration holding <c>Mfa:Push:Apns</c>.</param>
    public ApnsPushSender(IHttpClientFactory httpClientFactory, IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        var section = configuration.GetSection("Mfa:Push:Apns");
        _keyId = Required(section, "KeyId");
        _teamId = Required(section, "TeamId");
        _bundleId = Required(section, "BundleId");
        _key = ECDsa.Create();
        _key.ImportFromPem(Required(section, "PrivateKey"));
        _host = section.GetValue("UseSandbox", false) ? "https://api.sandbox.push.apple.com" : "https://api.push.apple.com";
    }

    /// <inheritdoc />
    public PushProvider Provider => PushProvider.APNs;

    /// <inheritdoc />
    public async Task SendAsync(PushMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_host}/3/device/{Uri.EscapeDataString(message.DeviceToken)}")
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = JsonContent.Create(new
            {
                aps = new { alert = new { title = "Sign-in request", body = "Open the app to approve or deny this request." }, sound = "default" },
                tenantId = message.TenantId,
                pushReference = message.Reference,
                choices = message.Choices,
                expiresAt = message.ExpiresAt.ToUnixTimeSeconds()
            })
        };
        request.Headers.TryAddWithoutValidation("authorization", "bearer " + GetToken());
        request.Headers.TryAddWithoutValidation("apns-topic", _bundleId);
        request.Headers.TryAddWithoutValidation("apns-push-type", "alert");
        request.Headers.TryAddWithoutValidation("apns-priority", "10");
        request.Headers.TryAddWithoutValidation("apns-expiration", message.ExpiresAt.ToUnixTimeSeconds().ToString());

        using var response = await _httpClientFactory.CreateClient(MfaServiceCollectionExtensions.HttpClientName)
            .SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <inheritdoc />
    public void Dispose() => _key.Dispose();

    private string GetToken()
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;
            if (_token is not null && now - _tokenIssuedAt < TimeSpan.FromMinutes(40))
            {
                return _token;
            }

            var input = PushJwt.Input(new { alg = "ES256", kid = _keyId }, new { iss = _teamId, iat = now.ToUnixTimeSeconds() });
            var signature = _key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            _token = input + "." + Base64Url.EncodeToString(signature);
            _tokenIssuedAt = now;
            return _token;
        }
    }

    private static string Required(IConfigurationSection section, string name)
        => section[name] is { Length: > 0 } value ? value : throw new InvalidOperationException($"Mfa:Push:Apns:{name} is not configured.");
}

/// <summary>FCM HTTP v1 sender using a service account from <c>Mfa:Push:Fcm</c>.</summary>
public sealed class FcmPushSender : IPushSender, IDisposable
{
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly RSA _key;
    private readonly string _projectId;
    private readonly string _clientEmail;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _accessTokenExpiresAt;

    /// <summary>Creates the FCM sender.</summary>
    /// <param name="httpClientFactory">HTTP client factory.</param>
    /// <param name="configuration">Configuration holding <c>Mfa:Push:Fcm</c>.</param>
    public FcmPushSender(IHttpClientFactory httpClientFactory, IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        var section = configuration.GetSection("Mfa:Push:Fcm");
        _projectId = Required(section, "ProjectId");
        _clientEmail = Required(section, "ClientEmail");
        _key = RSA.Create();
        _key.ImportFromPem(Required(section, "PrivateKey"));
    }

    /// <inheritdoc />
    public PushProvider Provider => PushProvider.FCM;

    /// <inheritdoc />
    public async Task SendAsync(PushMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        var ttl = Math.Max(1, (int)(message.ExpiresAt - DateTimeOffset.UtcNow).TotalSeconds);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{Uri.EscapeDataString(_projectId)}/messages:send")
        {
            Content = JsonContent.Create(new
            {
                message = new
                {
                    token = message.DeviceToken,
                    data = new Dictionary<string, string>
                    {
                        ["type"] = "mfa_push",
                        ["tenantId"] = message.TenantId,
                        ["pushReference"] = message.Reference,
                        ["choices"] = string.Join(',', message.Choices),
                        ["expiresAt"] = message.ExpiresAt.ToUnixTimeSeconds().ToString()
                    },
                    android = new { priority = "high", ttl = $"{ttl}s" }
                }
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetAccessTokenAsync(cancellationToken));

        using var response = await _httpClientFactory.CreateClient(MfaServiceCollectionExtensions.HttpClientName)
            .SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _key.Dispose();
        _gate.Dispose();
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (_accessToken is not null && now < _accessTokenExpiresAt)
            {
                return _accessToken;
            }

            var input = PushJwt.Input(
                new { alg = "RS256", typ = "JWT" },
                new
                {
                    iss = _clientEmail,
                    scope = "https://www.googleapis.com/auth/firebase.messaging",
                    aud = TokenEndpoint,
                    iat = now.ToUnixTimeSeconds(),
                    exp = now.AddMinutes(30).ToUnixTimeSeconds()
                });
            var signature = _key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = input + "." + Base64Url.EncodeToString(signature)
            });
            using var response = await _httpClientFactory.CreateClient(MfaServiceCollectionExtensions.HttpClientName)
                .PostAsync(TokenEndpoint, content, cancellationToken);
            response.EnsureSuccessStatusCode();

            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            _accessToken = body.RootElement.GetProperty("access_token").GetString()
                ?? throw new InvalidOperationException("FCM access token is missing.");
            _accessTokenExpiresAt = now.AddSeconds(Math.Max(60, body.RootElement.GetProperty("expires_in").GetInt32() - 60));
            return _accessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string Required(IConfigurationSection section, string name)
        => section[name] is { Length: > 0 } value ? value : throw new InvalidOperationException($"Mfa:Push:Fcm:{name} is not configured.");
}

internal static class PushJwt
{
    public static string Input(object header, object payload)
        => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(header))
           + "." + Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(payload));
}

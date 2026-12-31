using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CA.OSM.Execution.Infrastructure.Providers;

/// <summary>Sends push notifications through APNs for iOS and FCM HTTP v1 for other platforms.</summary>
public sealed class PushNotificationProvider : INotificationProvider, IDisposable
{
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";

    private readonly IHttpClientFactory _http;
    private readonly RSA? _fcmKey;
    private readonly string? _projectId;
    private readonly string? _clientEmail;
    private readonly SemaphoreSlim _fcmGate = new(1, 1);
    private string? _fcmToken;
    private DateTimeOffset _fcmExpires;

    private readonly ECDsa? _apnsKey;
    private readonly string? _keyId;
    private readonly string? _teamId;
    private readonly string? _bundleId;
    private readonly string _apnsHost;
    private readonly Lock _apnsGate = new();
    private string? _apnsToken;
    private DateTimeOffset _apnsIssued;

    /// <summary>Creates the provider from <c>Osm:Providers:Fcm</c> and <c>Osm:Providers:Apns</c>.</summary>
    /// <param name="http">HTTP client factory.</param>
    /// <param name="configuration">Configuration.</param>
    public PushNotificationProvider(IHttpClientFactory http, IConfiguration configuration)
    {
        _http = http;
        var fcm = configuration.GetSection("Osm:Providers:Fcm");
        if (ProviderHttp.Has(fcm, "ProjectId", "ClientEmail", "PrivateKey"))
        {
            _projectId = fcm["ProjectId"];
            _clientEmail = fcm["ClientEmail"];
            _fcmKey = RSA.Create();
            _fcmKey.ImportFromPem(fcm["PrivateKey"]!.Replace("\\n", "\n"));
        }

        var apns = configuration.GetSection("Osm:Providers:Apns");
        if (ProviderHttp.Has(apns, "KeyId", "TeamId", "BundleId", "PrivateKey"))
        {
            _keyId = apns["KeyId"];
            _teamId = apns["TeamId"];
            _bundleId = apns["BundleId"];
            _apnsKey = ECDsa.Create();
            _apnsKey.ImportFromPem(apns["PrivateKey"]!.Replace("\\n", "\n"));
        }
        _apnsHost = apns.GetValue("UseSandbox", false) ? "https://api.sandbox.push.apple.com" : "https://api.push.apple.com";
    }

    /// <inheritdoc />
    public string ChannelCode => Channels.Push;

    /// <inheritdoc />
    public Task<ProviderResult> SendAsync(NotificationRequest request, CancellationToken ct)
    {
        if (request.Platform == Platforms.Ios && _apnsKey is not null) return SendApnsAsync(request, ct);
        if (_fcmKey is not null) return SendFcmAsync(request, ct);
        return Task.FromResult(ProviderResult.Failed("PROVIDER_NOT_CONFIGURED"));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _fcmKey?.Dispose();
        _apnsKey?.Dispose();
        _fcmGate.Dispose();
    }

    private async Task<ProviderResult> SendApnsAsync(NotificationRequest request, CancellationToken ct)
    {
        var payload = new Dictionary<string, object>
        {
            ["aps"] = new { alert = new { title = request.Title, body = request.Body }, sound = request.Category?.Sound ?? "default" },
            ["notificationId"] = request.NotificationId.ToString(),
            ["data"] = request.Data
        };
        using var message = new HttpRequestMessage(HttpMethod.Post, $"{_apnsHost}/3/device/{Uri.EscapeDataString(request.Address)}")
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = JsonContent.Create(payload)
        };
        message.Headers.TryAddWithoutValidation("authorization", "bearer " + ApnsToken());
        message.Headers.TryAddWithoutValidation("apns-topic", _bundleId);
        message.Headers.TryAddWithoutValidation("apns-push-type", "alert");
        message.Headers.TryAddWithoutValidation("apns-priority", request.Category?.Importance is <= 2 ? "5" : "10");

        // The device token is part of the URL, so keep it out of traces.
        using var suppress = OpenTelemetry.SuppressInstrumentationScope.Begin();
        using var response = await _http.CreateClient(ProviderHttp.ClientName).SendAsync(message, ct);
        if (response.IsSuccessStatusCode)
        {
            return ProviderResult.Sent(response.Headers.TryGetValues("apns-id", out var ids) ? ids.FirstOrDefault() : null);
        }

        var reason = await ReadReasonAsync(response, ct);
        if (response.StatusCode == HttpStatusCode.Gone || reason is "BadDeviceToken" or "Unregistered" or "DeviceTokenNotForTopic")
        {
            return ProviderResult.Failed("INVALID_TOKEN", invalidTarget: true);
        }
        return ProviderResult.FromHttp(response.StatusCode);
    }

    private async Task<ProviderResult> SendFcmAsync(NotificationRequest request, CancellationToken ct)
    {
        var data = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (k, v) in request.Data)
        {
            if (k is "from" or "message_type" || k.StartsWith("google", StringComparison.OrdinalIgnoreCase) || k.StartsWith("gcm", StringComparison.OrdinalIgnoreCase)) continue;
            data[k] = v;
        }
        data["notificationId"] = request.NotificationId.ToString();

        var category = request.Category;
        using var message = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{Uri.EscapeDataString(_projectId!)}/messages:send")
        {
            Content = JsonContent.Create(new
            {
                message = new
                {
                    token = request.Address,
                    notification = new { title = request.Title, body = request.Body },
                    data,
                    android = new
                    {
                        priority = category?.Importance is >= 4 ? "high" : "normal",
                        notification = new
                        {
                            channel_id = category?.Code,
                            sound = category?.Sound,
                            icon = category?.Icon,
                            default_vibrate_timings = category?.Vibration ?? true
                        }
                    },
                    apns = new { payload = new { aps = new { sound = category?.Sound ?? "default" } } }
                }
            }, options: FcmJson)
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await FcmTokenAsync(ct));

        using var response = await _http.CreateClient(ProviderHttp.ClientName).SendAsync(message, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (response.IsSuccessStatusCode)
        {
            using var doc = JsonDocument.Parse(body);
            return ProviderResult.Sent(doc.RootElement.TryGetProperty("name", out var name) ? name.GetString() : null);
        }

        if (body.Contains("UNREGISTERED", StringComparison.Ordinal)
            || (response.StatusCode == HttpStatusCode.BadRequest && body.Contains("registration token", StringComparison.OrdinalIgnoreCase)))
        {
            return ProviderResult.Failed("INVALID_TOKEN", invalidTarget: true);
        }
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            _fcmExpires = DateTimeOffset.MinValue;
            return ProviderResult.Failed("HTTP_401", transient: true);
        }
        return ProviderResult.FromHttp(response.StatusCode);
    }

    private static readonly JsonSerializerOptions FcmJson = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private static async Task<string?> ReadReasonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return doc.RootElement.TryGetProperty("reason", out var r) ? r.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string ApnsToken()
    {
        lock (_apnsGate)
        {
            var now = DateTimeOffset.UtcNow;
            if (_apnsToken is not null && now - _apnsIssued < TimeSpan.FromMinutes(40)) return _apnsToken;
            var input = JwtInput(new { alg = "ES256", kid = _keyId }, new { iss = _teamId, iat = now.ToUnixTimeSeconds() });
            var signature = _apnsKey!.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            _apnsIssued = now;
            return _apnsToken = input + "." + Base64Url.EncodeToString(signature);
        }
    }

    private async Task<string> FcmTokenAsync(CancellationToken ct)
    {
        if (_fcmToken is { } cached && DateTimeOffset.UtcNow < _fcmExpires) return cached;
        await _fcmGate.WaitAsync(ct);
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (_fcmToken is not null && now < _fcmExpires) return _fcmToken;
            var input = JwtInput(new { alg = "RS256", typ = "JWT" }, new
            {
                iss = _clientEmail,
                scope = "https://www.googleapis.com/auth/firebase.messaging",
                aud = TokenEndpoint,
                iat = now.ToUnixTimeSeconds(),
                exp = now.AddMinutes(30).ToUnixTimeSeconds()
            });
            var signature = _fcmKey!.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = input + "." + Base64Url.EncodeToString(signature)
            });
            using var response = await _http.CreateClient(ProviderHttp.ClientName).PostAsync(TokenEndpoint, content, ct);
            response.EnsureSuccessStatusCode();
            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            _fcmToken = body.RootElement.GetProperty("access_token").GetString() ?? throw new InvalidOperationException("FCM access token is missing.");
            _fcmExpires = now.AddSeconds(Math.Max(60, body.RootElement.GetProperty("expires_in").GetInt32() - 60));
            return _fcmToken;
        }
        finally
        {
            _fcmGate.Release();
        }
    }

    private static string JwtInput(object header, object payload)
        => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(header)) + "." + Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(payload));
}

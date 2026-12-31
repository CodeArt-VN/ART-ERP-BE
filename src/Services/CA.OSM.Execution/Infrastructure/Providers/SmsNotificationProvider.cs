using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace CA.OSM.Execution.Infrastructure.Providers;

/// <summary>Sends SMS through the Twilio Messages API configured in <c>Osm:Providers:Twilio</c>.</summary>
public sealed class SmsNotificationProvider : INotificationProvider
{
    private readonly IHttpClientFactory _http;
    private readonly string? _url;
    private readonly string? _auth;
    private readonly string? _from;

    /// <summary>Creates the provider.</summary>
    /// <param name="http">HTTP client factory.</param>
    /// <param name="configuration">Configuration.</param>
    public SmsNotificationProvider(IHttpClientFactory http, IConfiguration configuration)
    {
        _http = http;
        var section = configuration.GetSection("Osm:Providers:Twilio");
        if (!ProviderHttp.Has(section, "AccountSid", "AuthToken", "From")) return;
        var sid = section["AccountSid"]!;
        _url = $"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(sid)}/Messages.json";
        _auth = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{sid}:{section["AuthToken"]}"));
        _from = section["From"];
    }

    /// <inheritdoc />
    public string ChannelCode => Channels.Sms;

    /// <inheritdoc />
    public async Task<ProviderResult> SendAsync(NotificationRequest request, CancellationToken ct)
    {
        if (_url is null || _from is null) return ProviderResult.Failed("PROVIDER_NOT_CONFIGURED");

        using var message = new HttpRequestMessage(HttpMethod.Post, _url)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["To"] = request.Address,
                ["From"] = _from,
                ["Body"] = string.IsNullOrWhiteSpace(request.Body) ? request.Title : request.Body
            })
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Basic", _auth);
        using var response = await _http.CreateClient(ProviderHttp.ClientName).SendAsync(message, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        string? sid = null;
        int? code = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("sid", out var s)) sid = s.GetString();
            if (doc.RootElement.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number) code = c.GetInt32();
        }
        catch (JsonException)
        {
        }

        if (response.IsSuccessStatusCode) return ProviderResult.Sent(sid);
        if (code is 21211 or 21610 or 21614) return ProviderResult.Failed($"TWILIO_{code}", invalidTarget: true);
        return ProviderResult.FromHttp(response.StatusCode);
    }
}

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CA.OSM.Execution.Infrastructure.Providers;

/// <summary>Posts notifications to the HTTPS endpoint configured in <c>Osm:Providers:Webhook</c>, signed with HMAC-SHA256.</summary>
public sealed class WebhookNotificationProvider : INotificationProvider
{
    private readonly IHttpClientFactory _http;
    private readonly Uri? _url;
    private readonly byte[]? _secret;

    /// <summary>Creates the provider.</summary>
    /// <param name="http">HTTP client factory.</param>
    /// <param name="configuration">Configuration.</param>
    public WebhookNotificationProvider(IHttpClientFactory http, IConfiguration configuration)
    {
        _http = http;
        var section = configuration.GetSection("Osm:Providers:Webhook");
        if (string.IsNullOrWhiteSpace(section["Url"])) return;
        _url = new Uri(section["Url"]!);
        if (_url.Scheme != Uri.UriSchemeHttps && !_url.IsLoopback)
            throw new InvalidOperationException("Osm:Providers:Webhook:Url must use HTTPS.");
        if (!string.IsNullOrEmpty(section["Secret"])) _secret = Encoding.UTF8.GetBytes(section["Secret"]!);
    }

    /// <inheritdoc />
    public string ChannelCode => Channels.Webhook;

    /// <inheritdoc />
    public async Task<ProviderResult> SendAsync(NotificationRequest request, CancellationToken ct)
    {
        if (_url is null) return ProviderResult.Failed("PROVIDER_NOT_CONFIGURED");

        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            request.TenantId,
            request.NotificationId,
            request.UserId,
            request.Title,
            request.Body,
            request.Data
        });
        using var message = new HttpRequestMessage(HttpMethod.Post, _url) { Content = new ByteArrayContent(body) };
        message.Content.Headers.ContentType = new("application/json");
        message.Headers.TryAddWithoutValidation("Idempotency-Key", $"{request.TenantId}:{request.NotificationId}:{request.UserId}");
        if (_secret is not null)
        {
            message.Headers.TryAddWithoutValidation("X-Signature", Convert.ToHexStringLower(HMACSHA256.HashData(_secret, body)));
        }

        using var response = await _http.CreateClient(ProviderHttp.ClientName).SendAsync(message, ct);
        return response.IsSuccessStatusCode ? ProviderResult.Sent() : ProviderResult.FromHttp(response.StatusCode);
    }
}

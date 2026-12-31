using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CA.OSM.Contracts;
using CA.OSM.Infrastructure.Helpers;
using Microsoft.Extensions.Options;

namespace CA.OSM.Infrastructure;

/// <summary>S2S client that pushes outbox events to CA.OSM.Execution.</summary>
public sealed class OsmExecutionClient
{
    /// <summary>HTTP client name.</summary>
    public const string ClientName = "osm-execution";

    private readonly IHttpClientFactory _factory;
    private readonly OsmOptions _options;
    private readonly S2SOptions _s2s;

    /// <summary>Creates the client.</summary>
    /// <param name="factory">HTTP client factory.</param>
    /// <param name="options">OSM options.</param>
    /// <param name="s2s">HMAC settings.</param>
    public OsmExecutionClient(IHttpClientFactory factory, IOptions<OsmOptions> options, IOptions<S2SOptions> s2s)
    {
        _factory = factory;
        _options = options.Value;
        _s2s = s2s.Value;
    }

    /// <summary>Posts a dispatch event to the execution plane.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="payload">Dispatch payload.</param>
    /// <param name="ct">Cancellation token.</param>
    public Task DispatchAsync(string tenantId, DispatchCampaignEvent payload, CancellationToken ct)
        => PostAsync(tenantId, "/api/v1/OSM/Execution/Internal/Dispatch", payload, ct);

    /// <summary>Posts a control event to the execution plane.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="payload">Control payload.</param>
    /// <param name="ct">Cancellation token.</param>
    public Task ControlAsync(string tenantId, CampaignControlEvent payload, CancellationToken ct)
        => PostAsync(tenantId, "/api/v1/OSM/Execution/Internal/Control", payload, ct);

    private async Task PostAsync<T>(string tenantId, string path, T payload, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_options.ExecutionHttpBase))
            throw new InvalidOperationException("Osm:ExecutionHttpBase is not configured.");

        var http = _factory.CreateClient(ClientName);
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(payload, options: SqlHelpers.Json)
        };
        request.Headers.TryAddWithoutValidation("X-Tenant-Id", tenantId);
        Sign(request, path, tenantId);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    private void Sign(HttpRequestMessage request, string pathAndQuery, string tenantId)
    {
        if (string.IsNullOrWhiteSpace(_s2s.HmacSecret)) return;
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var payload = timestamp + "\n" + request.Method.Method + "\n" + pathAndQuery + "\n" + tenantId;
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(_s2s.HmacSecret), Encoding.UTF8.GetBytes(payload));
        request.Headers.TryAddWithoutValidation("X-Timestamp", timestamp);
        request.Headers.TryAddWithoutValidation("X-Service-Id", "CA.OSM");
        request.Headers.TryAddWithoutValidation("X-HMAC-Signature", Convert.ToHexStringLower(hash));
    }
}

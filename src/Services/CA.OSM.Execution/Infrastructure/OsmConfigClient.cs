using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using CA.OSM.Execution.Contracts;
using CA.OSM.Execution.Infrastructure.Helpers;
using Microsoft.Extensions.Options;

namespace CA.OSM.Execution.Infrastructure;

/// <summary>Reads subscriber, preference and device data from CA.OSM via S2S HTTP.</summary>
public interface IOsmConfigClient
{
    /// <summary>Loads one page of subscribers for an audience.</summary>
    /// <param name="tenantId">Tenant key sent as <c>X-Tenant-Id</c>.</param>
    /// <param name="request">Audience and cursor.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The page.</returns>
    Task<SubscriberPage> GetSubscribersAsync(string tenantId, SubscriberQuery request, CancellationToken ct);

    /// <summary>Loads preference flags for one user.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="userKey">User key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Preferences. Combinations not listed are enabled.</returns>
    Task<PreferenceSummary> GetPreferencesAsync(string tenantId, string userKey, CancellationToken ct);

    /// <summary>Loads active device endpoints of one user.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="userKey">User key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Active devices.</returns>
    Task<DevicePage> GetDeviceEndpointsAsync(string tenantId, string userKey, CancellationToken ct);

    /// <summary>Writes in-app inbox rows on the config plane.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="items">Inbox rows.</param>
    /// <param name="ct">Cancellation token.</param>
    Task WriteInAppInboxAsync(string tenantId, IReadOnlyList<InAppInboxWrite> items, CancellationToken ct);

    /// <summary>Pushes a campaign checkpoint to the config plane.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="checkpoint">Checkpoint payload.</param>
    /// <param name="ct">Cancellation token.</param>
    Task CheckpointAsync(string tenantId, CampaignCheckpointEvent checkpoint, CancellationToken ct);
}

/// <summary>Subscriber page query sent to CA.OSM.</summary>
public sealed class SubscriberQuery
{
    /// <summary>Audience type: 1 DirectUsers, 2 AllActive, 3 SegmentQuery.</summary>
    public byte AudienceType { get; set; } = 2;

    /// <summary>Stored audience JSON.</summary>
    public string? AudienceJson { get; set; }

    /// <summary>Exclusive cursor. Empty starts at the first row.</summary>
    public string? Cursor { get; set; }

    /// <summary>Inclusive start of a batch range.</summary>
    public string? From { get; set; }

    /// <summary>Inclusive end of a batch range.</summary>
    public string? To { get; set; }

    /// <summary>Page size.</summary>
    public int Limit { get; set; } = 5000;

    /// <summary>Category used to resolve opt-out.</summary>
    public int IDCategory { get; set; }

    /// <summary>Channel used to resolve opt-out.</summary>
    public string? ChannelCode { get; set; }
}

/// <summary>One subscriber returned by CA.OSM.</summary>
public sealed class SubscriberRow
{
    /// <summary>Subscriber id used as the range cursor.</summary>
    public long Id { get; set; }

    /// <summary>User key.</summary>
    public string UserKey { get; set; } = string.Empty;

    /// <summary>Email address.</summary>
    public string? Email { get; set; }

    /// <summary>Phone number.</summary>
    public string? Phone { get; set; }

    /// <summary>Preferred language.</summary>
    public string PreferredLang { get; set; } = "vi";

    /// <summary>False when the user opted out of this category and channel.</summary>
    public bool IsEnabled { get; set; } = true;
}

/// <summary>Paged subscriber response.</summary>
public sealed class SubscriberPage
{
    /// <summary>Items.</summary>
    public List<SubscriberRow> Items { get; set; } = [];

    /// <summary>Next cursor.</summary>
    public string? Next { get; set; }

    /// <summary>Whether more data exists.</summary>
    public bool HasMore { get; set; }
}

/// <summary>Preference flags for one user.</summary>
public sealed class PreferenceSummary
{
    /// <summary>Preferred language.</summary>
    public string PreferredLang { get; set; } = "vi";

    /// <summary>Stored preference rows.</summary>
    public List<PreferenceItem> Items { get; set; } = [];
}

/// <summary>One stored preference.</summary>
public sealed class PreferenceItem
{
    /// <summary>Category id.</summary>
    public int IDCategory { get; set; }

    /// <summary>Channel code.</summary>
    public string ChannelCode { get; set; } = string.Empty;

    /// <summary>Whether delivery is enabled.</summary>
    public bool IsEnabled { get; set; } = true;
}

/// <summary>One device endpoint.</summary>
public sealed class DeviceRow
{
    /// <summary>Device id.</summary>
    public long Id { get; set; }

    /// <summary>Platform.</summary>
    public string Platform { get; set; } = string.Empty;

    /// <summary>Push token.</summary>
    public string Token { get; set; } = string.Empty;
}

/// <summary>Device list response.</summary>
public sealed class DevicePage
{
    /// <summary>Items.</summary>
    public List<DeviceRow> Items { get; set; } = [];
}

/// <summary>S2S client with HMAC-SHA256 signing.</summary>
public sealed class OsmConfigClient : IOsmConfigClient
{
    /// <summary>HTTP client name registered in DI.</summary>
    public const string ClientName = "osm-config";

    private readonly IHttpClientFactory _factory;
    private readonly OsmExecOptions _options;
    private readonly S2SOptions _s2s;

    /// <summary>Creates the client.</summary>
    /// <param name="factory">HTTP client factory.</param>
    /// <param name="options">Service options.</param>
    /// <param name="s2s">S2S HMAC settings.</param>
    public OsmConfigClient(IHttpClientFactory factory, IOptions<OsmExecOptions> options, IOptions<S2SOptions> s2s)
    {
        _factory = factory;
        _options = options.Value;
        _s2s = s2s.Value;
    }

    /// <inheritdoc />
    public Task<SubscriberPage> GetSubscribersAsync(string tenantId, SubscriberQuery request, CancellationToken ct)
    {
        var query = new StringBuilder("/api/v1/OSM/Subscription/Subscribers?");
        query.Append("audienceType=").Append(request.AudienceType);
        query.Append("&limit=").Append(Math.Clamp(request.Limit, 1, 10000));
        query.Append("&idCategory=").Append(request.IDCategory);
        if (!string.IsNullOrWhiteSpace(request.ChannelCode))
            query.Append("&channel=").Append(Uri.EscapeDataString(request.ChannelCode));
        if (!string.IsNullOrWhiteSpace(request.AudienceJson))
            query.Append("&audienceJson=").Append(Uri.EscapeDataString(request.AudienceJson));
        if (!string.IsNullOrWhiteSpace(request.Cursor))
            query.Append("&cursor=").Append(Uri.EscapeDataString(request.Cursor));
        if (!string.IsNullOrWhiteSpace(request.From))
            query.Append("&from=").Append(Uri.EscapeDataString(request.From));
        if (!string.IsNullOrWhiteSpace(request.To))
            query.Append("&to=").Append(Uri.EscapeDataString(request.To));
        return GetAsync<SubscriberPage>(tenantId, query.ToString(), ct);
    }

    /// <inheritdoc />
    public Task<PreferenceSummary> GetPreferencesAsync(string tenantId, string userKey, CancellationToken ct)
        => GetAsync<PreferenceSummary>(tenantId, "/api/v1/OSM/Subscription/Preferences/" + Uri.EscapeDataString(userKey), ct);

    /// <inheritdoc />
    public Task<DevicePage> GetDeviceEndpointsAsync(string tenantId, string userKey, CancellationToken ct)
        => GetAsync<DevicePage>(
            tenantId,
            "/api/v1/OSM/Subscription/DeviceEndpoints?userKey=" + Uri.EscapeDataString(userKey),
            ct);

    /// <inheritdoc />
    public Task WriteInAppInboxAsync(string tenantId, IReadOnlyList<InAppInboxWrite> items, CancellationToken ct)
        => PostAsync(tenantId, "/api/v1/OSM/Internal/InAppInbox", items, ct);

    /// <inheritdoc />
    public Task CheckpointAsync(string tenantId, CampaignCheckpointEvent checkpoint, CancellationToken ct)
        => PostAsync(tenantId, "/api/v1/OSM/Internal/Checkpoint", checkpoint, ct);

    private async Task<T> GetAsync<T>(string tenantId, string pathAndQuery, CancellationToken ct)
    {
        var settings = _options.ConfigService;
        if (string.IsNullOrWhiteSpace(settings.HttpBase))
            throw new InvalidOperationException("OsmExecution:ConfigService:HttpBase is not configured.");

        var http = _factory.CreateClient(ClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get, pathAndQuery);
        request.Headers.TryAddWithoutValidation("X-Tenant-Id", tenantId);
        Sign(request, pathAndQuery, tenantId, settings, _s2s);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(SqlHelpers.Json, ct))!;
    }

    private async Task PostAsync<T>(string tenantId, string path, T payload, CancellationToken ct)
    {
        var settings = _options.ConfigService;
        if (string.IsNullOrWhiteSpace(settings.HttpBase))
            throw new InvalidOperationException("OsmExecution:ConfigService:HttpBase is not configured.");

        var http = _factory.CreateClient(ClientName);
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(payload, options: SqlHelpers.Json)
        };
        request.Headers.TryAddWithoutValidation("X-Tenant-Id", tenantId);
        Sign(request, path, tenantId, settings, _s2s);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    private static void Sign(HttpRequestMessage request, string pathAndQuery, string tenantId, ConfigServiceOptions settings, S2SOptions s2s)
    {
        if (string.IsNullOrWhiteSpace(s2s.HmacSecret)) return;
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var payload = timestamp + "\n" + request.Method.Method + "\n" + pathAndQuery + "\n" + tenantId;
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(s2s.HmacSecret), Encoding.UTF8.GetBytes(payload));
        request.Headers.TryAddWithoutValidation("X-Timestamp", timestamp);
        request.Headers.TryAddWithoutValidation("X-Service-Id", settings.ServiceId);
        request.Headers.TryAddWithoutValidation("X-HMAC-Signature", Convert.ToHexStringLower(hash));
    }
}

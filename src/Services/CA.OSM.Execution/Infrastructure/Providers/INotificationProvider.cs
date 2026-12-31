using System.Net;
using CA.OSM.Execution.Infrastructure.Helpers;

namespace CA.OSM.Execution.Infrastructure.Providers;

/// <summary>One message to deliver to one address.</summary>
/// <param name="TenantId">Tenant of the notification.</param>
/// <param name="NotificationId">Notification id.</param>
/// <param name="UserId">Recipient user id.</param>
/// <param name="Address">Email, phone, device token or user id.</param>
/// <param name="Title">Rendered title.</param>
/// <param name="Body">Rendered body.</param>
/// <param name="Data">Custom data.</param>
/// <param name="Platform">Device platform for push.</param>
/// <param name="Category">Category display settings.</param>
public sealed record NotificationRequest(
    string TenantId,
    long NotificationId,
    string UserId,
    string Address,
    string Title,
    string Body,
    IReadOnlyDictionary<string, string> Data,
    string? Platform = null,
    CategoryRow? Category = null)
{
    /// <summary>Describes the request without the address or content.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"NotificationRequest {{ NotificationId = {NotificationId}, Platform = {Platform} }}";
}

/// <summary>Outcome of one provider call.</summary>
/// <param name="Status">Delivery status.</param>
/// <param name="ProviderMsgId">Provider message id.</param>
/// <param name="ErrorCode">Short error code.</param>
/// <param name="InvalidTarget">Whether the address or token is permanently invalid.</param>
/// <param name="Transient">Whether a retry may succeed.</param>
public sealed record ProviderResult(
    DeliveryStatus Status,
    string? ProviderMsgId = null,
    string? ErrorCode = null,
    bool InvalidTarget = false,
    bool Transient = false)
{
    /// <summary>Whether the provider accepted the message.</summary>
    public bool Success => Status is DeliveryStatus.Sent or DeliveryStatus.Delivered;

    /// <summary>Creates a success result.</summary>
    /// <param name="messageId">Provider message id.</param>
    /// <returns>The result.</returns>
    public static ProviderResult Sent(string? messageId = null) => new(DeliveryStatus.Sent, messageId);

    /// <summary>Creates a failure result.</summary>
    /// <param name="code">Error code.</param>
    /// <param name="invalidTarget">Whether the target is permanently invalid.</param>
    /// <param name="transient">Whether a retry may succeed.</param>
    /// <returns>The result.</returns>
    public static ProviderResult Failed(string code, bool invalidTarget = false, bool transient = false)
        => new(DeliveryStatus.Failed, null, code, invalidTarget, transient);

    /// <summary>Maps an HTTP failure status to a result.</summary>
    /// <param name="status">HTTP status.</param>
    /// <returns>The result.</returns>
    public static ProviderResult FromHttp(HttpStatusCode status)
    {
        var code = (int)status;
        return Failed($"HTTP_{code}", transient: code == 429 || code >= 500);
    }
}

/// <summary>Delivers messages over one channel.</summary>
public interface INotificationProvider
{
    /// <summary>Channel code served by this provider.</summary>
    string ChannelCode { get; }

    /// <summary>Sends one message.</summary>
    /// <param name="request">Message.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    Task<ProviderResult> SendAsync(NotificationRequest request, CancellationToken ct);
}

/// <summary>Accepts every message without contacting a provider. Enabled by <c>Osm:Providers:Simulate</c>.</summary>
public sealed class SimulatedNotificationProvider : INotificationProvider
{
    /// <summary>Creates a simulated provider.</summary>
    /// <param name="channelCode">Channel code.</param>
    public SimulatedNotificationProvider(string channelCode) => ChannelCode = channelCode;

    /// <inheritdoc />
    public string ChannelCode { get; }

    /// <inheritdoc />
    public Task<ProviderResult> SendAsync(NotificationRequest request, CancellationToken ct)
        => Task.FromResult(ProviderResult.Sent("sim"));
}

/// <summary>Shared HTTP client settings for providers.</summary>
internal static class ProviderHttp
{
    public const string ClientName = "osm-providers";

    public static bool Has(IConfigurationSection section, params string[] keys)
        => keys.All(k => !string.IsNullOrWhiteSpace(section[k]));
}

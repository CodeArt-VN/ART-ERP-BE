using System.Text.Json.Serialization;

namespace CA.OSM.Execution.Contracts;

/// <summary>How the recipients of a notification are selected.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AudienceType>))]
public enum AudienceType : byte
{
    /// <summary>An explicit list of user ids.</summary>
    DirectUsers = 1,

    /// <summary>Every active subscription of the tenant.</summary>
    AllActive = 2,

    /// <summary>Active subscriptions matching a <see cref="AudienceSegment"/>.</summary>
    SegmentQuery = 3
}

/// <summary>Delivery priority of a notification.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<NotificationPriority>))]
public enum NotificationPriority : byte
{
    /// <summary>Planned after other notifications.</summary>
    Low = 1,

    /// <summary>Default priority.</summary>
    Normal = 2,

    /// <summary>Planned first.</summary>
    High = 3
}

/// <summary>Whitelisted filters for <see cref="AudienceType.SegmentQuery"/>.</summary>
/// <param name="PreferredLang">Only users with this preferred language.</param>
/// <param name="HasEmail">Only users with (true) or without (false) an email address.</param>
/// <param name="HasPhone">Only users with (true) or without (false) a phone number.</param>
/// <param name="Platform">Only users with an active device on this platform.</param>
public sealed record AudienceSegment(
    string? PreferredLang = null,
    bool? HasEmail = null,
    bool? HasPhone = null,
    string? Platform = null);

/// <summary>Delivery status for a notification.</summary>
public enum NotificationStatus : byte
{
    /// <summary>Waiting for processing.</summary>
    Pending = 0,

    /// <summary>Being processed.</summary>
    Processing = 1,

    /// <summary>Finished.</summary>
    Done = 2,

    /// <summary>Failed.</summary>
    Failed = 3,

    /// <summary>Cancelled.</summary>
    Cancelled = 4
}

/// <summary>Request from another service to send a notification.</summary>
public sealed record NotificationRequestedEvent(
    string IdempotencyKey,
    string SourceService,
    string CategoryCode,
    string? TemplateCode,
    IReadOnlyList<string> Channels,
    AudienceType AudienceType,
    IReadOnlyList<string>? TargetUserIds = null,
    string? Title = null,
    string? Body = null,
    string? DataJson = null,
    NotificationPriority Priority = NotificationPriority.Normal,
    DateTime? ScheduleTime = null,
    AudienceSegment? Segment = null,
    int? IDBranch = null,
    string? SubTitle = null)
{
    /// <summary>Integration event type.</summary>
    public const string EventType = "OSM.NotificationRequested.v1";
}

/// <summary>Result of a notification after processing.</summary>
public sealed record NotificationCompletedEvent(
    long NotificationId,
    int ChannelCode,
    string? MessageId,
    byte Status)
{
    /// <summary>Integration event type.</summary>
    public const string EventType = "OSM.NotificationCompleted.v1";
}

/// <summary>Publishes notification completion events.</summary>
public interface INotificationCompletedPublisher
{
    /// <summary>Publishes a completion event.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="completed">Event.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task PublishAsync(string tenantId, NotificationCompletedEvent completed, CancellationToken cancellationToken = default);
}

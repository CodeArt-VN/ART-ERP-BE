using System.Text.Json.Serialization;

namespace CA.OSM.Contracts;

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

/// <summary>Whitelisted filters for <see cref="AudienceType.SegmentQuery"/>. All set filters must match.</summary>
/// <param name="PreferredLang">Only users with this preferred language.</param>
/// <param name="HasEmail">Only users with (true) or without (false) an email address.</param>
/// <param name="HasPhone">Only users with (true) or without (false) a phone number.</param>
/// <param name="Platform">Only users with an active device on this platform (IOS, ANDROID, WEB).</param>
public sealed record AudienceSegment(
    string? PreferredLang = null,
    bool? HasEmail = null,
    bool? HasPhone = null,
    string? Platform = null);

/// <summary>Request from another service to send a notification.</summary>
/// <param name="IdempotencyKey">Key unique per <paramref name="SourceService"/>. Repeating it never creates a second notification.</param>
/// <param name="SourceService">Name of the requesting service, for example <c>CA.CRM</c>.</param>
/// <param name="CategoryCode">Code of an active <c>tbl_OSM_Category</c>.</param>
/// <param name="TemplateCode">Optional template code. Content is rendered per channel and user language.</param>
/// <param name="Channels">Channel codes: INAPP, PUSH, EMAIL, SMS, WEBHOOK.</param>
/// <param name="AudienceType">Recipient selection mode.</param>
/// <param name="TargetUserIds">User ids for <see cref="AudienceType.DirectUsers"/>.</param>
/// <param name="Title">Title. Overrides the template subject when set.</param>
/// <param name="Body">Body. Overrides the template body when set.</param>
/// <param name="DataJson">JSON object with ClickAction, Link and template variables.</param>
/// <param name="Priority">Delivery priority.</param>
/// <param name="ScheduleTime">UTC time before which the notification is not sent.</param>
/// <param name="Segment">Filters for <see cref="AudienceType.SegmentQuery"/>.</param>
/// <param name="IDBranch">Optional branch snapshot.</param>
/// <param name="SubTitle">Optional subtitle.</param>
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

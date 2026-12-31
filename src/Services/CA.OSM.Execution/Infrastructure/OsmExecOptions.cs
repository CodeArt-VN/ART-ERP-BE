namespace CA.OSM.Execution.Infrastructure;

/// <summary>Settings bound from the <c>OsmExecution</c> configuration section.</summary>
public sealed class OsmExecOptions
{
    /// <summary>Roles allowed to manage campaigns.</summary>
    public string[] AdminRoles { get; set; } = [];

    /// <summary>Scope that also grants campaign management.</summary>
    public string AdminScope { get; set; } = "osm.admin";

    /// <summary>Lets every authenticated user manage campaigns. Intended for local development only.</summary>
    public bool AllowAnyAuthenticatedAdmin { get; set; }

    /// <summary>Largest number of user ids accepted for a direct-user campaign.</summary>
    public int MaxDirectUsers { get; set; } = 10000;

    /// <summary>Lifetime of the cached unread inbox count.</summary>
    public int UnreadCountCacheSeconds { get; set; } = 15;

    /// <summary>Background worker settings.</summary>
    public WorkerOptions Workers { get; set; } = new();

    /// <summary>Config-plane service endpoint used by the execution workers.</summary>
    public ConfigServiceOptions ConfigService { get; set; } = new();

    /// <summary>Users per batch, clamped to 5000-10000.</summary>
    public int BatchSize => Workers.BatchSize;

    /// <summary>Lease duration of a claimed batch.</summary>
    public int LeaseSeconds => Workers.LeaseSeconds;

    /// <summary>Attempts before a batch fails permanently.</summary>
    public int MaxRetries => Workers.MaxRetries;

    /// <summary>Concurrent provider calls inside one batch.</summary>
    public int SendsPerBatch => Workers.SendsPerBatch;

    /// <summary>Days of delivery log kept before purging.</summary>
    public int DeliveryRetentionDays => Workers.DeliveryRetentionDays;

    /// <summary>Checkpoint flush interval in milliseconds.</summary>
    public int CheckpointFlushMs => Workers.CheckpointFlushMs;
}

/// <summary>Settings for the config-plane service that the execution workers call.</summary>
public sealed class ConfigServiceOptions
{
    /// <summary>HTTP client name used for the config service.</summary>
    public string Name { get; set; } = "osm-config";

    /// <summary>Base URL of the config service.</summary>
    public string HttpBase { get; set; } = string.Empty;

    /// <summary>Service id sent in <c>X-Service-Id</c>.</summary>
    public string ServiceId { get; set; } = "CA.OSM.Execution";
}

/// <summary>HMAC settings bound from the <c>S2S</c> configuration section.</summary>
public sealed class S2SOptions
{
    /// <summary>Shared HMAC secret. Empty skips request signing.</summary>
    public string HmacSecret { get; set; } = string.Empty;

    /// <summary>Allowed service ids. Present so the section binds the same keys as CA.OSM.</summary>
    public string[] AllowedServiceIds { get; set; } = ["CA.OSM"];

    /// <summary>Accepted clock skew in seconds.</summary>
    public int ClockSkewSeconds { get; set; } = 300;
}

/// <summary>Background worker settings.</summary>
public sealed class WorkerOptions
{
    /// <summary>Whether the background workers run.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Tenants polled by the workers. Tenants are derived from requests or explicit configuration.</summary>
    public string[] Tenants { get; set; } = [];

    /// <summary>Delay between idle polls.</summary>
    public int PollIntervalMs { get; set; } = 1000;

    /// <summary>Users per batch, clamped to 5000-10000.</summary>
    public int BatchSize { get; set; } = 5000;

    /// <summary>Lease duration of a claimed batch.</summary>
    public int LeaseSeconds { get; set; } = 120;

    /// <summary>Attempts before a batch fails permanently.</summary>
    public int MaxRetries { get; set; } = 5;

    /// <summary>Concurrent provider calls inside one batch.</summary>
    public int SendsPerBatch { get; set; } = 16;

    /// <summary>Days of delivery log kept before purging.</summary>
    public int DeliveryRetentionDays { get; set; } = 90;

    /// <summary>Redis connection string for distributed rate limiting.</summary>
    public string? RedisConnection { get; set; }

    /// <summary>Checkpoint flush interval in milliseconds.</summary>
    public int CheckpointFlushMs { get; set; } = 1000;
}

/// <summary>Channel codes.</summary>
public static class Channels
{
    /// <summary>In-app inbox.</summary>
    public const string InApp = "INAPP";

    /// <summary>Mobile or web push.</summary>
    public const string Push = "PUSH";

    /// <summary>Email.</summary>
    public const string Email = "EMAIL";

    /// <summary>SMS.</summary>
    public const string Sms = "SMS";

    /// <summary>Outbound webhook.</summary>
    public const string Webhook = "WEBHOOK";

    /// <summary>Every supported channel.</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { InApp, Push, Email, Sms, Webhook };

    /// <summary>Normalizes a channel code.</summary>
    /// <param name="code">Raw code.</param>
    /// <returns>Upper-case trimmed code.</returns>
    public static string Normalize(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();
}

/// <summary>Device platforms.</summary>
public static class Platforms
{
    /// <summary>Apple iOS.</summary>
    public const string Ios = "IOS";

    /// <summary>Android.</summary>
    public const string Android = "ANDROID";

    /// <summary>Web push through FCM.</summary>
    public const string Web = "WEB";

    /// <summary>Every supported platform.</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Ios, Android, Web };
}

/// <summary>Status values of <c>tbl_OSM_ExecCampaign</c>.</summary>
public enum ExecCampaignStatus : byte
{
    /// <summary>Waiting for a worker.</summary>
    Pending = 0,

    /// <summary>Being split into batches.</summary>
    Planning = 1,

    /// <summary>Batches are being dispatched.</summary>
    Processing = 2,

    /// <summary>Finished without failures.</summary>
    Completed = 3,

    /// <summary>Finished with some failures.</summary>
    PartialFail = 4,

    /// <summary>Finished with no successful delivery.</summary>
    Failed = 5,

    /// <summary>Cancelled by a caller.</summary>
    Cancelled = 6
}

/// <summary>Status values of <c>tbl_OSM_ExecBatch</c>.</summary>
public enum ExecBatchStatus : byte
{
    /// <summary>Waiting for a worker.</summary>
    Queued = 0,

    /// <summary>Claimed by a worker.</summary>
    Leased = 1,

    /// <summary>Finished.</summary>
    Done = 2,

    /// <summary>Out of retries.</summary>
    Failed = 3,

    /// <summary>Cancelled with its campaign.</summary>
    Cancelled = 4
}

/// <summary>Status values of <c>tbl_OSM_ExecDelivery</c>.</summary>
public enum DeliveryStatus : byte
{
    /// <summary>Queued.</summary>
    Queued = 0,

    /// <summary>Accepted by the provider.</summary>
    Sent = 1,

    /// <summary>Confirmed delivered.</summary>
    Delivered = 2,

    /// <summary>Rejected or failed.</summary>
    Failed = 3,

    /// <summary>Bounced.</summary>
    Bounced = 4,

    /// <summary>Skipped because of opt-out or a missing address.</summary>
    Skipped = 5
}

/// <summary>Status values for <c>tbl_OSM_ExecInbox</c>.</summary>
public enum ExecInboxStatus : byte
{
    /// <summary>Waiting for processing.</summary>
    Pending = 0,

    /// <summary>Being processed.</summary>
    Processing = 1,

    /// <summary>Done.</summary>
    Done = 2,

    /// <summary>Failed.</summary>
    Failed = 3,

    /// <summary>Cancelled.</summary>
    Cancelled = 4
}

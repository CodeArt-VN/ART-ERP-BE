namespace CA.OSM.Execution.Contracts;

/// <summary>Payload written to <c>tbl_OSM_OutboxEvent</c> and consumed by the execution engine.</summary>
/// <param name="MessageId">Outbox event id used for inbox dedupe.</param>
/// <param name="CampaignId">Campaign id.</param>
/// <param name="TenantId">Tenant key.</param>
/// <param name="Epoch">Current epoch.</param>
/// <param name="DesiredState">Desired state after dispatch: Running.</param>
/// <param name="SnapshotJson">Immutable snapshot of the campaign at dispatch time.</param>
public sealed record DispatchCampaignEvent(
    Guid MessageId,
    long CampaignId,
    string TenantId,
    int Epoch,
    string DesiredState,
    string SnapshotJson)
{
    /// <summary>Integration event type.</summary>
    public const string EventType = "DispatchCampaign";
}

/// <summary>Control event written to the outbox when a user pauses, resumes or stops a campaign.</summary>
/// <param name="MessageId">Outbox event id used for inbox dedupe.</param>
/// <param name="CampaignId">Campaign id.</param>
/// <param name="TenantId">Tenant key.</param>
/// <param name="Epoch">New epoch after the control.</param>
/// <param name="Action">Pause, Resume or Stop.</param>
/// <param name="DesiredState">Desired state after the control.</param>
public sealed record CampaignControlEvent(
    Guid MessageId,
    long CampaignId,
    string TenantId,
    int Epoch,
    string Action,
    string DesiredState)
{
    /// <summary>Integration event type.</summary>
    public const string EventType = "CampaignControl";
}

/// <summary>Checkpoint event published after coalesced delivery progress.</summary>
/// <param name="TenantId">Tenant key.</param>
/// <param name="CampaignId">Campaign id.</param>
/// <param name="Epoch">Epoch of the campaign.</param>
/// <param name="Seq">Monotonic sequence number within the campaign.</param>
/// <param name="Processed">Total recipients processed.</param>
/// <param name="Sent">Total successfully sent.</param>
/// <param name="Failed">Total failed.</param>
/// <param name="ActualState">Execution actual state.</param>
/// <param name="ReportedAt">UTC timestamp.</param>
public sealed record CampaignCheckpointEvent(
    string TenantId,
    long CampaignId,
    int Epoch,
    long Seq,
    long Processed,
    long Sent,
    long Failed,
    string ActualState,
    DateTime ReportedAt)
{
    /// <summary>Integration event type.</summary>
    public const string EventType = "CampaignCheckpoint";
}

/// <summary>User contact snapshot sent by CA.Identity or CRM to the execution engine.</summary>
/// <param name="IDUser">User id.</param>
/// <param name="Email">Email address.</param>
/// <param name="Phone">Phone number.</param>
/// <param name="PreferredLang">Preferred language.</param>
/// <param name="IsDisabled">Whether the user is disabled.</param>
public sealed record UserSyncEvent(
    string IDUser,
    string? Email,
    string? Phone,
    string PreferredLang,
    bool IsDisabled)
{
    /// <summary>Integration event type.</summary>
    public const string EventType = "UserSync";
}

/// <summary>One in-app inbox row written by the execution plane.</summary>
/// <param name="UserKey">Recipient user key.</param>
/// <param name="CampaignId">Campaign id.</param>
/// <param name="Title">Title.</param>
/// <param name="Body">Body.</param>
/// <param name="ClickAction">Optional click action.</param>
public sealed record InAppInboxWrite(
    string UserKey,
    long CampaignId,
    string Title,
    string? Body,
    string? ClickAction);

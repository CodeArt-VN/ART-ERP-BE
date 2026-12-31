namespace CA.OSM.Features.Campaign;

/// <summary>Control request payload.</summary>
/// <param name="Action">Pause, Resume or Stop.</param>
public sealed record ControlRequest(string Action);

/// <summary>Result of a campaign control command.</summary>
/// <param name="Id">Campaign id.</param>
/// <param name="Epoch">Epoch after the command.</param>
/// <param name="DesiredState">Desired state after the command.</param>
public sealed record ControlResponse(int Id, int Epoch, string DesiredState);

/// <summary>Campaign progress read from the config plane header.</summary>
public sealed class CampaignProgress
{
    /// <summary>Campaign id.</summary>
    public int Id { get; set; }

    /// <summary>Current epoch.</summary>
    public int Epoch { get; set; }

    /// <summary>Desired state.</summary>
    public string DesiredState { get; set; } = string.Empty;

    /// <summary>Actual state reported by execution.</summary>
    public string ActualState { get; set; } = string.Empty;

    /// <summary>Last applied checkpoint sequence.</summary>
    public long LastCheckpointSeq { get; set; }

    /// <summary>Total recipients.</summary>
    public long TotalTarget { get; set; }

    /// <summary>Successfully sent.</summary>
    public long SentCount { get; set; }

    /// <summary>Failed sends.</summary>
    public long FailedCount { get; set; }

    /// <summary>Scheduled send time.</summary>
    public DateTime? ScheduleTime { get; set; }

    /// <summary>Completion time.</summary>
    public DateTime? CompletedDate { get; set; }
}

/// <summary>SSE progress event.</summary>
/// <param name="Type">Event type.</param>
/// <param name="CampaignId">Campaign id.</param>
/// <param name="TotalTarget">Total recipients.</param>
/// <param name="Processed">Recipients processed.</param>
/// <param name="Sent">Successfully sent.</param>
/// <param name="Failed">Failed sends.</param>
/// <param name="DesiredState">Desired state.</param>
/// <param name="ActualState">Actual state.</param>
/// <param name="Timestamp">UTC timestamp.</param>
public sealed record CampaignStreamEvent(
    string Type,
    int CampaignId,
    long TotalTarget,
    long Processed,
    long Sent,
    long Failed,
    string DesiredState,
    string ActualState,
    DateTime Timestamp);

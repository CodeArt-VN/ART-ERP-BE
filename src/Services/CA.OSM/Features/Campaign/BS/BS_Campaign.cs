namespace CA.OSM.Features.Campaign;

/// <summary>Business rules for campaign control and progress.</summary>
public static partial class BS_Campaign
{
    /// <summary>Validates a control request.</summary>
    /// <param name="request">Control request.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(ControlRequest? request)
    {
        if (request is null) return "Control request is required.";
        if (string.IsNullOrWhiteSpace(request.Action)) return "Action is required.";
        if (request.Action is not ("Pause" or "Resume" or "Stop"))
            return "Action must be Pause, Resume, or Stop.";
        return null;
    }

    /// <summary>Whether the desired-state transition is allowed.</summary>
    /// <param name="currentState">Current desired state.</param>
    /// <param name="action">Pause, Resume or Stop.</param>
    /// <returns>True when allowed.</returns>
    public static bool IsValidTransition(string currentState, string action) => (currentState, action) switch
    {
        ("Scheduled", "Pause") or ("Scheduled", "Stop") => true,
        ("Running", "Pause") or ("Running", "Stop") => true,
        ("Paused", "Resume") or ("Paused", "Stop") => true,
        _ => false
    };

    /// <summary>Maps a control action to the next desired state.</summary>
    /// <param name="action">Pause, Resume or Stop.</param>
    /// <returns>The next desired state.</returns>
    public static string DesiredStateOf(string action) => action switch
    {
        "Pause" => "Paused",
        "Resume" => "Running",
        "Stop" => "Stopped",
        _ => throw new InvalidOperationException($"Unknown action: {action}")
    };
}

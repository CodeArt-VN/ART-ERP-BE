namespace CA.OSM.Features.Shared;

/// <summary>
/// Details returned when an API action fails with status 400.
/// </summary>
public sealed class ErrorDetail
{
    /// <summary>
    /// Human-readable error message.
    /// </summary>
    public string Detail { get; set; } = string.Empty;
}

/// <summary>
/// Health status payload.
/// </summary>
public sealed class HealthStatusResponse
{
    /// <summary>
    /// Process or readiness status.
    /// </summary>
    public string Status { get; set; } = string.Empty;
}

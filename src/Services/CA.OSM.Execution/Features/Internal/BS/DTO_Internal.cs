namespace CA.OSM.Execution.Features.Internal;

/// <summary>Result of ingesting a dispatch or control command.</summary>
/// <param name="Accepted">Whether the command was applied or already seen.</param>
/// <param name="Duplicate">Whether the message id had already been ingested.</param>
public sealed record IngestAccepted(bool Accepted, bool Duplicate);

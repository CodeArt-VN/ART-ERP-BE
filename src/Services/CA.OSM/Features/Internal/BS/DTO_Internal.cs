namespace CA.OSM.Features.Internal;

/// <summary>Accepted campaign created by Internal Enqueue.</summary>
/// <param name="CampaignId">Campaign id.</param>
/// <param name="RequestId">Stable request id.</param>
/// <param name="DesiredState">Scheduled or Running.</param>
/// <param name="Duplicate">Whether the idempotency key had already been accepted.</param>
public sealed record EnqueueAccepted(int CampaignId, Guid RequestId, string DesiredState, bool Duplicate);

/// <summary>Result of applying a checkpoint to the campaign header.</summary>
/// <param name="Applied">Whether the checkpoint belonged to the current epoch and was stored.</param>
public sealed record CheckpointAccepted(bool Applied);

/// <summary>Result of writing in-app inbox rows.</summary>
/// <param name="Written">Rows inserted.</param>
public sealed record InAppInboxAccepted(int Written);

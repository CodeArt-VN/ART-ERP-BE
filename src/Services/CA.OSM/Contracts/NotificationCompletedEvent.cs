namespace CA.OSM.Contracts;

/// <summary>Raised when every batch of a notification has finished.</summary>
/// <param name="NotificationId">Notification id.</param>
/// <param name="RequestId">Request id returned at enqueue time.</param>
/// <param name="SourceService">Service that requested the notification.</param>
/// <param name="Status">Final status: 3 Completed, 4 PartialFail, 5 Failed.</param>
/// <param name="TotalTarget">Number of targeted users.</param>
/// <param name="TotalSent">Successful user-channel deliveries.</param>
/// <param name="TotalFailed">Failed user-channel deliveries.</param>
/// <param name="CompletedDate">UTC completion time.</param>
public sealed record NotificationCompletedEvent(
    long NotificationId,
    Guid RequestId,
    string SourceService,
    byte Status,
    int TotalTarget,
    int TotalSent,
    int TotalFailed,
    DateTime CompletedDate)
{
    /// <summary>Integration event type.</summary>
    public const string EventType = "OSM.NotificationCompleted.v1";
}

/// <summary>Receives completion events. Replace the default logging publisher to forward them to a broker.</summary>
public interface INotificationCompletedPublisher
{
    /// <summary>Publishes a completion event after it was committed.</summary>
    /// <param name="tenantId">Tenant of the notification.</param>
    /// <param name="completed">Completion event.</param>
    /// <param name="cancellationToken">Cancels publishing.</param>
    /// <returns>A task that completes when the event was handed over.</returns>
    Task PublishAsync(string tenantId, NotificationCompletedEvent completed, CancellationToken cancellationToken = default);
}

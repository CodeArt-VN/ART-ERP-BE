using System.Text.Json;
using CA.OSM.Infrastructure.Helpers;
using StackExchange.Redis;

namespace CA.OSM.Infrastructure;

/// <summary>Publishes campaign control commands. Redis is optional; outbox remains the durable path.</summary>
public interface ICampaignControlPublisher
{
    /// <summary>Publishes a control command on <c>osm:ctrl:{tenantId}:{campaignId}</c> when Redis is configured.</summary>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="campaignId">Campaign id.</param>
    /// <param name="epoch">New epoch.</param>
    /// <param name="action">Pause, Resume or Stop.</param>
    /// <param name="desiredState">Desired state after the command.</param>
    /// <param name="ct">Cancellation token.</param>
    Task PublishAsync(string tenantId, int campaignId, int epoch, string action, string desiredState, CancellationToken ct);
}

/// <summary>Redis Pub/Sub publisher. No-ops when Redis is not configured.</summary>
public sealed class CampaignControlPublisher : ICampaignControlPublisher
{
    private readonly IConnectionMultiplexer? _redis;

    /// <summary>Creates the publisher.</summary>
    /// <param name="redis">Optional Redis multiplexer.</param>
    public CampaignControlPublisher(IConnectionMultiplexer? redis) => _redis = redis;

    /// <inheritdoc />
    public async Task PublishAsync(string tenantId, int campaignId, int epoch, string action, string desiredState, CancellationToken ct)
    {
        if (_redis is null) return;
        var channel = RedisChannel.Literal($"osm:ctrl:{tenantId}:{campaignId}");
        var payload = JsonSerializer.Serialize(new { campaignId, epoch, action, desiredState }, SqlHelpers.Json);
        await _redis.GetSubscriber().PublishAsync(channel, payload);
    }
}

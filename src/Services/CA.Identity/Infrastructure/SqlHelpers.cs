using System.Text.Json;
using CA.DAL;

namespace CA.Identity.Infrastructure;

/// <summary>Shared SQL helpers for Identity outbox and permission cache.</summary>
public static class SqlHelpers
{
    /// <summary>Logical cache prefix for compiled user permissions.</summary>
    public const string PermissionCachePrefix = "auth:perms:";

    /// <summary>Writes one outbox event in the current DAL transaction.</summary>
    /// <param name="db">Tenant-scoped data access.</param>
    /// <param name="eventType">Event type name.</param>
    /// <param name="payload">Serializable payload.</param>
    /// <param name="cancellationToken">Cancels the insert.</param>
    /// <returns>A task that completes when the row is written.</returns>
    public static Task WriteOutboxEventAsync(this IDataAccess db, string eventType, object payload, CancellationToken cancellationToken = default)
        => db.ExecuteAsync(
            """
            INSERT INTO dbo.tbl_ID_OutboxEvent (Id, TenantId, EventType, PayloadJson, OccurredAt, RetryCount)
            VALUES (@Id, @TenantId, @EventType, @PayloadJson, SYSUTCDATETIME(), 0)
            """,
            new
            {
                Id = Guid.NewGuid(),
                db.TenantId,
                EventType = eventType,
                PayloadJson = JsonSerializer.Serialize(payload)
            },
            cancellationToken);

    /// <summary>Drops cached permission sets for the current tenant.</summary>
    /// <param name="db">Tenant-scoped data access.</param>
    /// <param name="userId">Optional user whose cache entry is dropped. Null drops every permission cache entry.</param>
    public static void InvalidatePermissionCache(this IDataAccess db, string? userId = null)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            db.InvalidateCachePrefix(PermissionCachePrefix);
            return;
        }

        db.InvalidateCache(PermissionCachePrefix + userId);
    }
}

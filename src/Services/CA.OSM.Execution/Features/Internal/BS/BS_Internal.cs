using CA.DAL;
using CA.OSM.Execution.Infrastructure.Helpers;

namespace CA.OSM.Execution.Features.Internal;

/// <summary>Business rules for Execution Plane ingest.</summary>
public static partial class BS_Internal
{
    /// <summary>Inserts an inbox row. Returns false when the message id was already stored.</summary>
    /// <param name="db">Execution data access.</param>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="messageId">Dedupe key.</param>
    /// <param name="messageType">Dispatch, Control or UserSync.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True when this is the first delivery of the message.</returns>
    public static async Task<bool> TryAcceptAsync(IDataAccess db, string tenantId, Guid messageId, string messageType, CancellationToken ct)
    {
        try
        {
            await db.ExecuteAsync(
                """
                INSERT INTO dbo.tbl_OSM_ExecInbox (TenantId, MessageId, MessageType)
                VALUES (@TenantId, @MessageId, @MessageType)
                """,
                new { TenantId = tenantId, MessageId = messageId, MessageType = messageType }, ct);
            return true;
        }
        catch (Exception ex) when (SqlHelpers.IsDuplicateKey(ex))
        {
            return false;
        }
    }
}

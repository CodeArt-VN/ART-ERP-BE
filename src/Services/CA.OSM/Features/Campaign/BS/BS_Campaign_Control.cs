using System.Text.Json;
using CA.DAL;
using CA.OSM.Contracts;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;

namespace CA.OSM.Features.Campaign;

public static partial class BS_Campaign
{
    /// <summary>Applies Pause, Resume or Stop and writes a control outbox row in one transaction.</summary>
    /// <param name="db">Tenant data access.</param>
    /// <param name="id">Campaign id.</param>
    /// <param name="request">Control request.</param>
    /// <param name="actor">Caller name.</param>
    /// <param name="tenantId">Tenant key.</param>
    /// <param name="redis">Optional Redis publisher.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Control result, HTTP status and error.</returns>
    public static async Task<(ControlResponse? Result, int Status, string? Error)> Control(
        IDataAccess db,
        int id,
        ControlRequest request,
        string actor,
        string tenantId,
        ICampaignControlPublisher? redis,
        CancellationToken ct)
    {
        var error = Validate(request);
        if (error is not null) return (null, StatusCodes.Status400BadRequest, error);

        {
            var result = await UseDb.InTransactionAsync(db, async () =>
            {
                var campaign = await db.QueryFirstOrDefaultAsync<CampaignState>(
                    """
                    SELECT Id, Epoch, DesiredState
                    FROM dbo.tbl_OSM_Campaign WITH (UPDLOCK, ROWLOCK)
                    WHERE Id = @Id AND IsDeleted = 0
                    """,
                    new { Id = id }, ct);
                if (campaign is null) return ((ControlResponse?)null, StatusCodes.Status404NotFound, (string?)null);
                if (!IsValidTransition(campaign.DesiredState, request.Action))
                    return (null, StatusCodes.Status400BadRequest, $"Invalid state transition from {campaign.DesiredState} with {request.Action}.");

                var newState = DesiredStateOf(request.Action);
                var newEpoch = campaign.Epoch + 1;
                await db.ExecuteAsync(
                    """
                    UPDATE dbo.tbl_OSM_Campaign
                    SET DesiredState = @NewState,
                        Epoch = @Epoch,
                        ModifiedBy = @ModifiedBy,
                        ModifiedDate = SYSUTCDATETIME()
                    WHERE Id = @Id
                    """,
                    new { campaign.Id, NewState = newState, Epoch = newEpoch, ModifiedBy = actor }, ct);

                var eventId = await db.ExecuteScalarAsync<Guid>(
                    """
                    INSERT INTO dbo.tbl_OSM_OutboxEvent (EventType, CampaignId, Epoch, PayloadJson, Status)
                    OUTPUT INSERTED.EventId
                    VALUES (@EventType, @CampaignId, @Epoch, @PayloadJson, 0)
                    """,
                    new
                    {
                        EventType = CampaignControlEvent.EventType,
                        CampaignId = campaign.Id,
                        Epoch = newEpoch,
                        PayloadJson = "{}"
                    }, ct);

                var payload = new CampaignControlEvent(eventId, campaign.Id, tenantId, newEpoch, request.Action, newState);
                await db.ExecuteAsync(
                    "UPDATE dbo.tbl_OSM_OutboxEvent SET PayloadJson = @PayloadJson WHERE EventId = @EventId",
                    new { EventId = eventId, PayloadJson = JsonSerializer.Serialize(payload, SqlHelpers.Json) }, ct);

                return (new ControlResponse(campaign.Id, newEpoch, newState), StatusCodes.Status200OK, (string?)null);
            }, ct);

            if (result.Item1 is { } ok && redis is not null)
                await redis.PublishAsync(tenantId, ok.Id, ok.Epoch, request.Action, ok.DesiredState, ct);

            return result;
        }
    }

    private sealed class CampaignState
    {
        public int Id { get; set; }
        public int Epoch { get; set; }
        public string DesiredState { get; set; } = string.Empty;
    }
}

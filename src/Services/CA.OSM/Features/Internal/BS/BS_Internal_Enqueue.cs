using System.Text.Json;
using CA.DAL;
using CA.OSM.Contracts;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;
using Microsoft.Extensions.Options;

namespace CA.OSM.Features.Internal;

public static partial class BS_Internal
{
    /// <summary>Validates, preflights and stores a campaign plus outbox row in one transaction.</summary>
    /// <param name="db">Tenant data access.</param>
    /// <param name="options">Service options.</param>
    /// <param name="request">Enqueue request.</param>
    /// <param name="actor">Caller name.</param>
    /// <param name="tenantId">Tenant key written into the outbox payload.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The accepted campaign, or an error message.</returns>
    public static async Task<(EnqueueAccepted? Accepted, string? Error)> Enqueue(
        IDataAccess db,
        IOptions<OsmOptions> options,
        NotificationRequestedEvent request,
        string actor,
        string tenantId,
        CancellationToken ct)
    {
        var error = Validate(request, options.Value, out var normalized);
        if (error is not null) return (null, error);

        var requestId = SqlHelpers.RequestIdOf(normalized!.SourceService, normalized.IdempotencyKey);
        var existing = await db.QueryFirstOrDefaultAsync<ExistingCampaign>(
            "SELECT Id, DesiredState FROM dbo.tbl_OSM_Campaign WHERE RequestId = @RequestId AND IsDeleted = 0",
            new { RequestId = requestId }, ct);
        if (existing is not null)
            return (new EnqueueAccepted(existing.Id, requestId, existing.DesiredState, true), null);

        var (categoryId, templateId, preflight) = await PreflightAsync(db, normalized, ct);
        if (preflight is not null) return (null, preflight);

        var scheduled = normalized.ScheduleTime is { } at && at > DateTime.UtcNow;
        var state = scheduled ? "Scheduled" : "Running";
        var audienceJson = AudienceJsonOf(normalized);
        var snapshot = JsonSerializer.Serialize(new
        {
            Channels = normalized.Channels,
            ChannelsCsv = string.Join(',', normalized.Channels),
            AudienceType = (byte)normalized.AudienceType,
            AudienceJson = audienceJson,
            Title = normalized.Title,
            Body = normalized.Body,
            DataJson = normalized.DataJson,
            IDCategory = categoryId,
            TemplateCode = normalized.TemplateCode,
            TemplateId = templateId
        }, SqlHelpers.Json);

        try
        {
            var accepted = await UseDb.InTransactionAsync(db, async () =>
            {
                var campaignId = await db.ExecuteScalarAsync<int>(
                    """
                    INSERT INTO dbo.tbl_OSM_Campaign
                        (RequestId, SourceService, IDBranch, IDCategory, IDTemplate, ChannelsCsv, AudienceType, AudienceJson,
                         Title, SubTitle, Body, DataJson, Priority, ScheduleTime, Epoch, DesiredState, ActualState, CreatedBy)
                    OUTPUT INSERTED.Id
                    VALUES
                        (@RequestId, @SourceService, @IDBranch, @IDCategory, @IDTemplate, @ChannelsCsv, @AudienceType, @AudienceJson,
                         @Title, @SubTitle, @Body, @DataJson, @Priority, @ScheduleTime, 1, @DesiredState, @DesiredState, @CreatedBy)
                    """,
                    new
                    {
                        RequestId = requestId,
                        SourceService = SqlHelpers.Ansi(normalized.SourceService, 50),
                        normalized.IDBranch,
                        IDCategory = categoryId,
                        IDTemplate = templateId,
                        ChannelsCsv = SqlHelpers.Ansi(string.Join(',', normalized.Channels), 100),
                        AudienceType = (byte)normalized.AudienceType,
                        AudienceJson = audienceJson,
                        Title = SqlHelpers.Truncate(normalized.Title, 300),
                        SubTitle = SqlHelpers.Truncate(normalized.SubTitle, 300),
                        normalized.Body,
                        normalized.DataJson,
                        Priority = (byte)normalized.Priority,
                        normalized.ScheduleTime,
                        DesiredState = state,
                        CreatedBy = actor
                    }, ct);

                if (!scheduled)
                {
                    var payload = new DispatchCampaignEvent(Guid.Empty, campaignId, tenantId, 1, "Running", snapshot);
                    var eventId = await db.ExecuteScalarAsync<Guid>(
                        """
                        INSERT INTO dbo.tbl_OSM_OutboxEvent (EventType, CampaignId, Epoch, PayloadJson, Status)
                        OUTPUT INSERTED.EventId
                        VALUES (@EventType, @CampaignId, 1, @PayloadJson, 0)
                        """,
                        new
                        {
                            EventType = DispatchCampaignEvent.EventType,
                            CampaignId = campaignId,
                            PayloadJson = JsonSerializer.Serialize(payload with { MessageId = Guid.Empty }, SqlHelpers.Json)
                        }, ct);

                    await db.ExecuteAsync(
                        "UPDATE dbo.tbl_OSM_OutboxEvent SET PayloadJson = @PayloadJson WHERE EventId = @EventId",
                        new
                        {
                            EventId = eventId,
                            PayloadJson = JsonSerializer.Serialize(payload with { MessageId = eventId }, SqlHelpers.Json)
                        }, ct);
                }

                return new EnqueueAccepted(campaignId, requestId, state, false);
            }, ct);
            return (accepted, null);
        }
        catch (Exception ex) when (SqlHelpers.IsDuplicateKey(ex))
        {
            var dup = await db.QueryFirstOrDefaultAsync<ExistingCampaign>(
                "SELECT Id, DesiredState FROM dbo.tbl_OSM_Campaign WHERE RequestId = @RequestId AND IsDeleted = 0",
                new { RequestId = requestId }, ct);
            return dup is null
                ? (null, "Duplicate campaign was not found.")
                : (new EnqueueAccepted(dup.Id, requestId, dup.DesiredState, true), null);
        }
    }

    /// <summary>Builds the stored audience JSON for a request.</summary>
    /// <param name="request">Normalized request.</param>
    /// <returns>Audience JSON or null.</returns>
    public static string? AudienceJsonOf(NotificationRequestedEvent request) => request.AudienceType switch
    {
        AudienceType.DirectUsers => JsonSerializer.Serialize(request.TargetUserIds, SqlHelpers.Json),
        AudienceType.SegmentQuery => JsonSerializer.Serialize(request.Segment, SqlHelpers.Json),
        _ => null
    };

    private sealed class ExistingCampaign
    {
        public int Id { get; set; }
        public string DesiredState { get; set; } = string.Empty;
    }
}

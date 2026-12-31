using System.Text.Json;
using CA.DAL;
using CA.OSM.Contracts;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;
using Microsoft.Extensions.Options;

namespace CA.OSM.Features.Internal;

/// <summary>Business rules for Config Plane internal S2S actions.</summary>
public static partial class BS_Internal
{
    /// <summary>Validates and normalizes an enqueue request.</summary>
    /// <param name="request">Request.</param>
    /// <param name="options">Service options.</param>
    /// <param name="normalized">Normalized request when valid.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(NotificationRequestedEvent? request, OsmOptions options, out NotificationRequestedEvent? normalized)
    {
        normalized = null;
        if (request is null) return "Request is required.";
        if (!IsAscii(request.IdempotencyKey, 128)) return "IdempotencyKey is required (ASCII, max 128).";
        if (!IsAscii(request.SourceService, 50)) return "SourceService is required (ASCII, max 50).";
        if (string.IsNullOrWhiteSpace(request.CategoryCode) || request.CategoryCode.Trim().Length > 50) return "CategoryCode is required (max 50).";
        if (request.TemplateCode is not null && !IsAscii(request.TemplateCode, 100)) return "TemplateCode must be ASCII (max 100).";

        var channels = (request.Channels ?? []).Select(Channels.Normalize).Distinct(StringComparer.Ordinal).ToArray();
        if (channels.Length == 0) return "At least one channel is required.";
        if (channels.FirstOrDefault(c => !Channels.All.Contains(c)) is { } bad) return $"Unknown channel '{bad}'.";

        if (!Enum.IsDefined(request.AudienceType)) return "AudienceType is invalid.";
        if (!Enum.IsDefined(request.Priority)) return "Priority is invalid.";
        if (request.Title?.Length > 300) return "Title is longer than 300 characters.";
        if (request.SubTitle?.Length > 300) return "SubTitle is longer than 300 characters.";
        if (request.TemplateCode is null && string.IsNullOrWhiteSpace(request.Title) && string.IsNullOrWhiteSpace(request.Body))
            return "TemplateCode or Title/Body is required.";

        if (!string.IsNullOrWhiteSpace(request.DataJson))
        {
            if (request.DataJson.Length > 32_000) return "DataJson is too large.";
            try
            {
                using var doc = JsonDocument.Parse(request.DataJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return "DataJson must be a JSON object.";
            }
            catch (JsonException)
            {
                return "DataJson is not valid JSON.";
            }
        }

        string[]? users = null;
        AudienceSegment? segment = null;
        switch (request.AudienceType)
        {
            case AudienceType.DirectUsers:
                users = (request.TargetUserIds ?? []).Select(u => u?.Trim() ?? string.Empty).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (users.Length == 0) return "TargetUserIds is required for DirectUsers.";
                if (users.Length > options.MaxDirectUsers) return $"TargetUserIds accepts at most {options.MaxDirectUsers} users.";
                if (users.Any(u => u.Length is 0 or > 128)) return "Each user id must be 1-128 characters.";
                break;
            case AudienceType.SegmentQuery:
                segment = request.Segment;
                if (segment is null || (segment.PreferredLang is null && segment.HasEmail is null && segment.HasPhone is null && segment.Platform is null))
                    return "Segment with at least one filter is required for SegmentQuery.";
                if (segment.PreferredLang is not null && !IsAscii(segment.PreferredLang, 10)) return "Segment.PreferredLang is invalid.";
                var platform = segment.Platform?.Trim().ToUpperInvariant();
                if (platform is not null && !Platforms.All.Contains(platform)) return "Segment.Platform must be IOS, ANDROID or WEB.";
                segment = segment with { PreferredLang = segment.PreferredLang?.Trim().ToLowerInvariant(), Platform = platform };
                break;
        }

        normalized = request with
        {
            IdempotencyKey = request.IdempotencyKey.Trim(),
            SourceService = request.SourceService.Trim(),
            CategoryCode = request.CategoryCode.Trim(),
            TemplateCode = request.TemplateCode?.Trim(),
            Channels = channels,
            TargetUserIds = users,
            Segment = segment,
            DataJson = string.IsNullOrWhiteSpace(request.DataJson) ? null : request.DataJson,
            ScheduleTime = request.ScheduleTime is { } at ? ToUtc(at) : null
        };
        return null;
    }

    /// <summary>Runs channel and template preflight checks.</summary>
    /// <param name="db">Tenant data access.</param>
    /// <param name="request">Normalized request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Category id, template id and error.</returns>
    public static async Task<(int CategoryId, int? TemplateId, string? Error)> PreflightAsync(
        IDataAccess db, NotificationRequestedEvent request, CancellationToken ct)
    {
        var categories = await db.GetCategoriesAsync(ct);
        var category = categories.FirstOrDefault(c => c.Code.Equals(request.CategoryCode, StringComparison.OrdinalIgnoreCase));
        if (category is null) return (0, null, $"Category '{request.CategoryCode}' was not found.");

        var enabled = (await db.GetChannelsAsync(ct)).Select(c => c.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var channel in request.Channels)
        {
            if (!enabled.Contains(channel)) return (0, null, $"Channel '{channel}' is disabled or missing.");
        }

        int? templateId = null;
        if (!string.IsNullOrWhiteSpace(request.TemplateCode))
        {
            var templates = await db.GetTemplatesAsync(request.TemplateCode, ct);
            if (templates.Count == 0) return (0, null, $"Template '{request.TemplateCode}' was not found.");
            foreach (var channel in request.Channels)
            {
                var ofChannel = templates.Where(t => t.ChannelCode.Equals(channel, StringComparison.OrdinalIgnoreCase)).ToList();
                if (ofChannel.Count == 0) return (0, null, $"Template '{request.TemplateCode}' has no '{channel}' content.");
                var renderer = new ContentRenderer(ofChannel, request.Title, request.Body, request.DataJson, channel == Channels.Email);
                var rendered = renderer.For("vi");
                if (string.IsNullOrWhiteSpace(rendered.Title) && string.IsNullOrWhiteSpace(rendered.Body))
                    return (0, null, $"Template '{request.TemplateCode}' does not render for channel '{channel}'.");
            }

            templateId = templates[0].Id;
        }

        return (category.Id, templateId, null);
    }

    private static bool IsAscii(string? value, int max)
    {
        var v = value?.Trim();
        return !string.IsNullOrEmpty(v) && v.Length <= max && v.All(char.IsAscii);
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Local => value.ToUniversalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        _ => value
    };
}

using System.Text.Json;
using CA.OSM.Execution.Contracts;
using CA.OSM.Execution.Infrastructure.Helpers;

namespace CA.OSM.Execution.Infrastructure.Workers;

/// <summary>Immutable campaign payload stored in <c>tbl_OSM_ExecCampaign.SnapshotJson</c>.</summary>
public sealed class CampaignSnapshot
{
    /// <summary>Comma-separated channel codes.</summary>
    public string ChannelsCsv { get; set; } = string.Empty;

    /// <summary>Channel list when the snapshot stores an array.</summary>
    public string[]? Channels { get; set; }

    /// <summary>Audience type.</summary>
    public byte AudienceType { get; set; } = (byte)Contracts.AudienceType.AllActive;

    /// <summary>Audience JSON.</summary>
    public string? AudienceJson { get; set; }

    /// <summary>Title override.</summary>
    public string? Title { get; set; }

    /// <summary>Body override.</summary>
    public string? Body { get; set; }

    /// <summary>Custom data JSON.</summary>
    public string? DataJson { get; set; }

    /// <summary>Category id used for opt-out.</summary>
    public int IDCategory { get; set; }

    /// <summary>Parses a snapshot, falling back to AllActive.</summary>
    /// <param name="json">Stored JSON.</param>
    /// <returns>The snapshot.</returns>
    public static CampaignSnapshot Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new CampaignSnapshot();
        try
        {
            return JsonSerializer.Deserialize<CampaignSnapshot>(json, SqlHelpers.Json) ?? new CampaignSnapshot();
        }
        catch (JsonException)
        {
            return new CampaignSnapshot();
        }
    }

    /// <summary>Returns the channels to dispatch.</summary>
    /// <returns>Normalized unique channel codes.</returns>
    public IReadOnlyList<string> ChannelList()
    {
        var raw = Channels is { Length: > 0 }
            ? Channels
            : ChannelsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return raw
            .Select(Infrastructure.Channels.Normalize)
            .Where(c => Infrastructure.Channels.All.Contains(c))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}

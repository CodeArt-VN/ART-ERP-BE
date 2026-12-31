using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CA.OSM.Execution.Infrastructure.Helpers;

/// <summary>Rendered title and body.</summary>
/// <param name="Title">Title.</param>
/// <param name="Body">Body.</param>
public sealed record RenderedContent(string Title, string Body);

/// <summary>Renders notification content per language from templates and <c>DataJson</c> variables.</summary>
public sealed partial class ContentRenderer
{
    private readonly Dictionary<string, RenderedContent> _byLang = new(StringComparer.OrdinalIgnoreCase);
    private readonly IReadOnlyList<TemplateRow> _templates;
    private readonly string? _title;
    private readonly string? _body;
    private readonly bool _htmlEncode;

    /// <summary>Creates a renderer for one notification and channel.</summary>
    /// <param name="templates">Templates of the notification's code for this channel.</param>
    /// <param name="title">Title override.</param>
    /// <param name="body">Body override.</param>
    /// <param name="dataJson">JSON object with variables.</param>
    /// <param name="htmlEncode">Whether substituted variables are HTML-encoded.</param>
    public ContentRenderer(IReadOnlyList<TemplateRow> templates, string? title, string? body, string? dataJson, bool htmlEncode)
    {
        _templates = templates;
        _title = string.IsNullOrWhiteSpace(title) ? null : title;
        _body = string.IsNullOrWhiteSpace(body) ? null : body;
        _htmlEncode = htmlEncode;
        Data = Parse(dataJson);
    }

    /// <summary>Flattened top-level values of <c>DataJson</c>.</summary>
    public IReadOnlyDictionary<string, string> Data { get; }

    /// <summary>Click action or link from <c>DataJson</c>.</summary>
    public string? ClickAction => Data.GetValueOrDefault("ClickAction") ?? Data.GetValueOrDefault("Link");

    /// <summary>Returns content for <paramref name="lang"/>, falling back to <c>vi</c> and then any template.</summary>
    /// <param name="lang">Preferred language.</param>
    /// <returns>Rendered content.</returns>
    public RenderedContent For(string? lang)
    {
        lang = string.IsNullOrWhiteSpace(lang) ? "vi" : lang;
        if (_byLang.TryGetValue(lang, out var cached)) return cached;

        var template = _templates.FirstOrDefault(t => t.Lang.Equals(lang, StringComparison.OrdinalIgnoreCase))
            ?? _templates.FirstOrDefault(t => t.Lang.Equals("vi", StringComparison.OrdinalIgnoreCase))
            ?? _templates.FirstOrDefault();
        var content = new RenderedContent(
            Render(_title ?? template?.Subject ?? string.Empty, false),
            Render(_body ?? template?.Body ?? string.Empty, _htmlEncode));
        _byLang[lang] = content;
        return content;
    }

    private string Render(string text, bool encode)
        => text.Contains("{{", StringComparison.Ordinal)
            ? Placeholder().Replace(text, m => Data.TryGetValue(m.Groups[1].Value, out var v) ? (encode ? WebUtility.HtmlEncode(v) : v) : m.Value)
            : text;

    private static Dictionary<string, string> Parse(string? json)
    {
        var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json)) return data;
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return data;
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            data[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? string.Empty : p.Value.GetRawText();
        }
        return data;
    }

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_.-]+)\s*\}\}")]
    private static partial Regex Placeholder();
}

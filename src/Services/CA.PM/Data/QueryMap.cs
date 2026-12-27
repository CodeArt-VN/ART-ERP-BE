using System.Text.Json;

namespace CA.PM.Data;

internal static class QueryMap
{
    public static Dictionary<string, string> From(HttpRequest request)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in request.Query)
        {
            map[kv.Key] = kv.Value.ToString();
        }

        return map;
    }

    public static List<int> ParseIds(string? raw)
    {
        var ids = new List<int>();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return ids;
        }

        var text = raw.Trim();
        if (text.StartsWith('['))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<JsonElement>>(text);
                if (parsed is not null)
                {
                    foreach (var item in parsed)
                    {
                        if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var n))
                        {
                            ids.Add(n);
                        }
                        else if (item.ValueKind == JsonValueKind.String && int.TryParse(item.GetString(), out var s))
                        {
                            ids.Add(s);
                        }
                    }

                    return ids.Distinct().ToList();
                }
            }
            catch (JsonException)
            {
            }
        }

        foreach (var part in text.Replace("[", "").Replace("]", "").Replace("\"", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(part, out var id))
            {
                ids.Add(id);
            }
        }

        return ids.Distinct().ToList();
    }

    public static List<string> ParseStrings(string? raw)
    {
        var values = new List<string>();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return values;
        }

        var text = raw.Trim();
        if (text.StartsWith('['))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<string>>(text);
                if (parsed is not null)
                {
                    return parsed.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                }
            }
            catch (JsonException)
            {
            }
        }

        foreach (var part in text.Replace("[", "").Replace("]", "").Replace("\"", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            values.Add(part);
        }

        return values;
    }

    public static bool IncludeDeleted(Dictionary<string, string> q)
        => q.TryGetValue("IsDeleted", out var raw)
           && (string.Equals(raw, "skipped", StringComparison.OrdinalIgnoreCase)
               || (bool.TryParse(raw, out var flag) && flag));

    public static bool? Flag(Dictionary<string, string> q, string key)
    {
        if (!q.TryGetValue(key, out var raw) || string.Equals(raw, "skipped", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return bool.TryParse(raw, out var value) ? value : null;
    }

    public static int Skip(Dictionary<string, string> q)
        => q.TryGetValue("Skip", out var raw) && int.TryParse(raw, out var skip) ? Math.Max(0, skip) : 0;

    public static int Take(Dictionary<string, string> q)
        => q.TryGetValue("Take", out var raw) && int.TryParse(raw, out var take) && take > 0 ? take : 200;
}

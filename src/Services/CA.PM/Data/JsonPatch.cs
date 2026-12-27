using System.Text.Json;

namespace CA.PM.Data;

internal static class JsonPatch
{
    private static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase)
    {
        "CreatedBy", "CreatedDate", "ModifiedBy", "ModifiedDate", "IsDisabled", "IsDeleted", "_Staff", "_state", "_uid"
    };

    public static bool Has(JsonElement item, string name)
        => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out _);

    public static string? Str(JsonElement item, string name)
    {
        if (!Try(item, name, out var p) || p.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return p.ValueKind == JsonValueKind.String ? p.GetString() : p.ToString();
    }

    public static int? Int(JsonElement item, string name)
    {
        if (!Try(item, name, out var p) || p.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        if (p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var n))
        {
            return n;
        }

        return int.TryParse(p.ToString(), out var s) ? s : null;
    }

    public static decimal? Dec(JsonElement item, string name)
    {
        if (!Try(item, name, out var p) || p.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        if (p.ValueKind == JsonValueKind.Number && p.TryGetDecimal(out var n))
        {
            return n;
        }

        return decimal.TryParse(p.ToString(), out var s) ? s : null;
    }

    public static bool? Bool(JsonElement item, string name)
    {
        if (!Try(item, name, out var p) || p.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        if (p.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return p.GetBoolean();
        }

        return bool.TryParse(p.ToString(), out var s) ? s : null;
    }

    public static DateTime? Date(JsonElement item, string name)
    {
        if (!Try(item, name, out var p) || p.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        if (p.ValueKind == JsonValueKind.String && DateTime.TryParse(p.GetString(), out var d))
        {
            return d;
        }

        return DateTime.TryParse(p.ToString(), out var s) ? s : null;
    }

    public static IEnumerable<JsonElement> Array(JsonElement item, string name)
    {
        if (!Try(item, name, out var p) || p.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var el in p.EnumerateArray())
        {
            yield return el;
        }
    }

    public static List<int> IntArray(JsonElement item, string name)
    {
        var ids = new List<int>();
        foreach (var el in Array(item, name))
        {
            if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var n))
            {
                ids.Add(n);
            }
            else if (int.TryParse(el.ToString(), out var s))
            {
                ids.Add(s);
            }
        }

        return ids;
    }

    public static bool ShouldSkip(string name) => Skip.Contains(name);

    private static bool Try(JsonElement item, string name, out JsonElement value)
    {
        value = default;
        if (item.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (item.TryGetProperty(name, out value))
        {
            return true;
        }

        foreach (var prop in item.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        return false;
    }
}

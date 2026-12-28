using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CA.DAL;

/// <summary>Converts legacy query-string filters into a <see cref="QueryRequest"/>.</summary>
public static class LegacyQuery
{
    private static readonly (string Suffix, string Op)[] Suffixes =
    [
        ("_eq", "="), ("_ne", "<>"), ("_in", "IN"), ("_gt", ">"), ("_ge", ">="), ("_lt", "<"), ("_le", "<=")
    ];

    /// <summary>Builds a query from legacy query-string parameters. Unknown keys are ignored.</summary>
    /// <typeparam name="T">DTO type.</typeparam>
    /// <param name="query">Query-string parameters.</param>
    /// <param name="allowDeleted">Whether <c>IsDeleted</c> may widen the result.</param>
    /// <returns>The query definition.</returns>
    public static QueryRequest Parse<T>(IReadOnlyDictionary<string, string> query, bool allowDeleted = false) where T : class, new()
    {
        var table = TableMetadata<T>.Instance;
        var map = new Dictionary<string, string>(query, StringComparer.OrdinalIgnoreCase);
        var result = new QueryRequest();
        var conditions = new List<FilterNode>();

        if (map.TryGetValue("_AdvanceConfig", out var advanced) && !string.IsNullOrWhiteSpace(advanced))
        {
            var config = Decode(advanced);
            result.TimeFrame = config.TimeFrame;
            if (config.Transform?.Filter is { } filter) conditions.Add(filter);
            result.OrderBy = config.OrderBy is { Count: > 0 } ? config.OrderBy : KnownSort(table, config.SortBy);
            result.Keyword = config.Keyword;
        }

        foreach (var (key, raw) in map)
        {
            var value = raw?.Trim();
            if (string.IsNullOrEmpty(value) || value is "undefined" or "[object Object]") continue;

            switch (key.ToLowerInvariant())
            {
                case "keyword":
                    if (table.SearchFields.Length > 0 && value != "null") result.Keyword = value;
                    continue;
                case "skip":
                    if (int.TryParse(value, CultureInfo.InvariantCulture, out var skip)) result.Skip = skip;
                    continue;
                case "take":
                    if (int.TryParse(value, CultureInfo.InvariantCulture, out var take)) result.Take = take;
                    continue;
                case "sortby":
                    var sort = KnownSort(table, value);
                    if (sort.Count > 0) result.OrderBy = sort;
                    continue;
                case "_advanceconfig":
                    continue;
            }

            if (table.Find(key) is { } field)
            {
                if (field == table.IsDeleted)
                {
                    if (!allowDeleted) continue;
                    if (value.Equals("skipped", StringComparison.OrdinalIgnoreCase)) result.IncludeDeleted = true;
                    else if (bool.TryParse(value, out var deleted)) conditions.Add(FilterNode.Where(field.Name, "=", deleted));
                    continue;
                }

                if (field.Hidden || !field.CanFilter) continue;
                if (field == table.IsDisabled && value.Equals("skipped", StringComparison.OrdinalIgnoreCase))
                {
                    result.IncludeDisabled = true;
                    continue;
                }

                if (Default(field, value) is { } node) conditions.Add(node);
                continue;
            }

            if (Suffixed(table, key, value) is { } suffixed) conditions.Add(suffixed);
        }

        if (conditions.Count > 0)
        {
            result.Transform = new QueryTransform { Filter = FilterNode.Group("AND", [.. conditions]) };
        }

        return result;
    }

    private static QueryRequest Decode(string encoded)
    {
        try
        {
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(encoded.Replace(' ', '+')));
            return JsonSerializer.Deserialize<QueryRequest>(json, QueryRequest.JsonOptions) ?? new QueryRequest();
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            throw new CrudException("Invalid _AdvanceConfig.");
        }
    }

    private static List<QueryColumn> KnownSort<T>(TableMetadata<T> table, string? sortBy) where T : class, new()
        => QueryBuilder<T>.ParseSortBy(sortBy)
            .Where(c => table.Find(c.Property) is { Hidden: false, CanSort: true })
            .ToList();

    private static FilterNode? Default(FieldMetadata field, string value)
    {
        var isList = value.StartsWith('[');
        switch (field.Type)
        {
            case FieldType.String:
                if (value == "null") return null;
                if (isList || field.Column.Equals("Status", StringComparison.OrdinalIgnoreCase)) return ListNode(field, "IN", value);
                return FilterNode.Where(field.Name, "contains", value);
            case FieldType.Bool:
                return TryValue(field, value, out var flag) ? FilterNode.Where(field.Name, "=", flag) : null;
            case FieldType.Date:
            case FieldType.DateTime:
                if (!TryValue(field, value, out var date) || date is not DateTime day) return null;
                return FilterNode.Group("AND",
                    FilterNode.Where(field.Name, ">=", day.Date),
                    FilterNode.Where(field.Name, "<", day.Date.AddDays(1)));
            case FieldType.Int:
            case FieldType.Guid:
                return ListNode(field, "IN", value);
            default:
                if (isList) return ListNode(field, "IN", value);
                return TryValue(field, value, out var scalar) ? FilterNode.Where(field.Name, "=", scalar) : null;
        }
    }

    private static FilterNode? Suffixed<T>(TableMetadata<T> table, string key, string value) where T : class, new()
    {
        foreach (var (suffix, op) in Suffixes)
        {
            if (!key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
            if (table.Find(key[..^suffix.Length]) is not { Hidden: false, CanFilter: true } field) continue;
            if (op == "IN" || (op is "=" or "<>" && (value.StartsWith('[') || field.Column.Equals("Status", StringComparison.OrdinalIgnoreCase)
                || (op == "<>" && field.Type == FieldType.Int))))
            {
                return ListNode(field, op == "<>" ? "NOT IN" : "IN", value);
            }

            return Compare(field, op, value);
        }

        if (key.EndsWith("From", StringComparison.OrdinalIgnoreCase) && table.Find(key[..^4]) is { Hidden: false, CanFilter: true } from)
        {
            return Compare(from, ">=", value);
        }

        if (key.EndsWith("To", StringComparison.OrdinalIgnoreCase) && table.Find(key[..^2]) is { Hidden: false, CanFilter: true } to)
        {
            return Compare(to, "<=", value);
        }

        return null;
    }

    private static FilterNode? Compare(FieldMetadata field, string op, string value)
    {
        if (!QueryOperators.For(field.Type).Contains(op)) return null;
        return TryValue(field, value, out var parsed) ? FilterNode.Where(field.Name, op, parsed) : null;
    }

    private static FilterNode? ListNode(FieldMetadata field, string op, string value)
    {
        if (!QueryOperators.For(field.Type).Contains(op)) return null;
        var items = new List<object?>();
        foreach (var item in SplitList(value))
        {
            if (item.Equals("null", StringComparison.OrdinalIgnoreCase))
            {
                if (field.IsNullable && field.Type != FieldType.String) items.Add(null);
                continue;
            }

            if (TryValue(field, item, out var parsed)) items.Add(parsed);
        }

        return items.Count == 0 ? null : FilterNode.Where(field.Name, op, items);
    }

    internal static IEnumerable<string> SplitList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [];
        var text = raw.Trim();
        if (text.StartsWith('['))
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    return doc.RootElement.EnumerateArray()
                        .Select(e => e.ValueKind switch
                        {
                            JsonValueKind.String => e.GetString() ?? string.Empty,
                            JsonValueKind.Null => "null",
                            _ => e.GetRawText()
                        })
                        .Where(s => s.Length > 0)
                        .ToList();
                }
            }
            catch (JsonException)
            {
            }
        }

        return text.Replace("[", "").Replace("]", "").Replace("\"", "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static bool TryValue(FieldMetadata field, string value, out object? parsed)
    {
        parsed = null;
        if (value.Equals("null", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            parsed = FieldValue.FromString(field, value);
            return parsed is not null;
        }
        catch (CrudException)
        {
            return false;
        }
    }
}

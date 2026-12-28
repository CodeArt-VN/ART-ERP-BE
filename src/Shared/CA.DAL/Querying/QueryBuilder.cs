using System.Data;
using System.Text.Json;
using Dapper;

namespace CA.DAL;

/// <summary>Translates a <see cref="QueryRequest"/> into parameterized SQL.</summary>
internal sealed class QueryBuilder<T> where T : class, new()
{
    private readonly TableMetadata<T> _table = TableMetadata<T>.Instance;
    private readonly SqlCommandBuilder _cmd = new();
    private readonly string _tenantId;
    private readonly DalOptions _options;
    private readonly CrudScope? _scope;
    private readonly bool _allowDeleted;
    private int _conditions;
    private bool _filtersDisabled;
    private bool _filtersDeleted;

    public QueryBuilder(string tenantId, DalOptions options, CrudScope? scope, bool allowDeleted)
    {
        _tenantId = tenantId;
        _options = options;
        _scope = scope;
        _allowDeleted = allowDeleted;
    }

    public DynamicParameters Parameters => _cmd.Parameters;

    public string BuildList(QueryRequest query)
    {
        var where = BuildWhere(query);
        var order = BuildOrder(query);
        var (skip, take) = Paging(query);
        return $"{_table.SelectFrom} WHERE {where} ORDER BY {order} OFFSET {_cmd.Param(skip, DbType.Int32)} ROWS FETCH NEXT {_cmd.Param(take, DbType.Int32)} ROWS ONLY";
    }

    public string BuildSelect(QueryRequest query, IReadOnlyList<string> fields)
    {
        if (fields.Count == 0) throw new ArgumentException("At least one field is required.", nameof(fields));
        var select = fields.Select(name =>
        {
            var field = _table.Find(name);
            if (field is null || (field.Hidden && field != _table.IsDeleted))
            {
                throw new InvalidOperationException($"Field '{name}' cannot be selected on {typeof(T).Name}.");
            }

            return $"{field.Sql} AS {SqlIdentifier.QuotePart(field.Name)}";
        });
        var columns = string.Join(", ", select);
        return $"SELECT {columns} FROM {_table.From} WHERE {BuildWhere(query)}";
    }

    public (string Sql, List<(string Alias, string Title)> Columns) BuildAggregate(QueryRequest query)
    {
        var select = new List<string>();
        var group = new List<string>();
        var columns = new List<(string Alias, string Title)>();
        var outputs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Output(string expression, string property, string? title, string fallback)
        {
            var alias = $"c{columns.Count}";
            var name = string.IsNullOrWhiteSpace(title) ? fallback : title.Trim();
            if (columns.Any(c => c.Title.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new CrudException($"Duplicate result column '{name}'.");
            }

            select.Add($"{expression} AS [{alias}]");
            columns.Add((alias, name));
            outputs.TryAdd(name, $"[{alias}]");
            outputs.TryAdd(property, $"[{alias}]");
        }

        if (query.Interval is { Property: { Length: > 0 } intervalProperty } interval)
        {
            var field = Field(intervalProperty);
            if (!field.CanGroup || field.Type is not (FieldType.Date or FieldType.DateTime))
            {
                throw new CrudException($"'{field.Name}' cannot be used as an interval.");
            }

            var expression = IntervalSql(field.Sql, interval.Type);
            group.Add(expression);
            Output(expression, field.Name, interval.Title, field.Name);
        }

        foreach (var column in query.CompareBy ?? [])
        {
            var field = Field(column.Property);
            if (!field.CanGroup) throw new CrudException($"'{field.Name}' cannot be grouped.");
            group.Add(field.Sql);
            Output(field.Sql, field.Name, column.Title, field.Name);
        }

        foreach (var column in query.MeasureBy ?? [])
        {
            var field = Field(column.Property);
            if (!field.CanAggregate) throw new CrudException($"'{field.Name}' cannot be aggregated.");
            var method = (column.Method ?? string.Empty).Trim().ToLowerInvariant();
            if (method == "average") method = "avg";
            var numeric = field.Type is FieldType.Int or FieldType.Decimal;
            var expression = method switch
            {
                "count" => $"COUNT({field.Sql})",
                "count distinct" => $"COUNT(DISTINCT {field.Sql})",
                "sum" when numeric => $"SUM({field.Sql})",
                "avg" when numeric => $"AVG(CAST({field.Sql} AS DECIMAL(38, 9)))",
                "min" when field.Type != FieldType.Bool => $"MIN({field.Sql})",
                "max" when field.Type != FieldType.Bool => $"MAX({field.Sql})",
                _ => throw new CrudException($"Unsupported aggregate '{column.Method}' for '{field.Name}'.")
            };
            Output(expression, field.Name, column.Title, $"{method.Replace(' ', '_')}_{field.Name}");
        }

        if (select.Count == 0) throw new CrudException("CompareBy, MeasureBy or Interval is required.");

        var where = BuildWhere(query);
        var order = new List<string>();
        foreach (var column in SortColumns(query))
        {
            if (column.Property is null || !outputs.TryGetValue(column.Property.Trim(), out var alias))
            {
                throw new CrudException($"'{column.Property}' is not a result column.");
            }

            order.Add($"{alias} {Direction(column.Method)}");
        }

        if (order.Count == 0)
        {
            order.AddRange(columns.Take(Math.Max(group.Count, 1)).Select(c => $"[{c.Alias}]"));
        }

        var (skip, take) = Paging(query);
        var groupBy = group.Count == 0 ? string.Empty : $" GROUP BY {string.Join(", ", group)}";
        var sql = $"SELECT {string.Join(", ", select)} FROM {_table.From} WHERE {where}{groupBy} ORDER BY {string.Join(", ", order.Distinct())} OFFSET {_cmd.Param(skip, DbType.Int32)} ROWS FETCH NEXT {_cmd.Param(take, DbType.Int32)} ROWS ONLY";
        return (sql, columns);
    }

    private string BuildWhere(QueryRequest query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.IncludeDeleted && !_allowDeleted) throw new CrudException("Deleted rows cannot be listed.");

        var filters = new List<string>();
        if (query.Transform?.Filter is { } root && Filter(root, 0) is { } filter) filters.Add(filter);
        if (TimeFrameSql(query.TimeFrame) is { } time) filters.Add(time);
        if (KeywordSql(query.Keyword) is { } keyword) filters.Add(keyword);

        var where = CrudExtensions.Mandatory<T>(_tenantId, _cmd, _scope, query.IncludeDeleted || _filtersDeleted);
        if (_table.IsDisabled is { Hidden: false } disabled && !query.IncludeDisabled && !_filtersDisabled)
        {
            where.Add($"{disabled.Sql} = 0");
        }

        where.AddRange(filters);
        return CrudExtensions.Join(where);
    }

    private string? Filter(FilterNode node, int depth)
    {
        if (depth > _options.MaxFilterDepth) throw new CrudException("Filter is nested too deeply.");
        var dimension = node.Dimension?.Trim();
        var isGroup = string.Equals(dimension, "logical", StringComparison.OrdinalIgnoreCase)
            || (string.IsNullOrEmpty(dimension) && node.Logicals is { Count: > 0 });

        if (isGroup)
        {
            var op = (node.Operator ?? "AND").Trim().ToUpperInvariant();
            if (op is not ("AND" or "OR")) throw new CrudException($"Unsupported logical operator '{node.Operator}'.");
            var parts = (node.Logicals ?? [])
                .Where(child => child is not null)
                .Select(child => Filter(child, depth + 1))
                .Where(part => part is not null)
                .ToList();
            return parts.Count switch
            {
                0 => null,
                1 => parts[0],
                _ => $"({string.Join($" {op} ", parts)})"
            };
        }

        if (string.IsNullOrEmpty(dimension)) return null;
        if (++_conditions > _options.MaxFilterConditions) throw new CrudException("Too many filter conditions.");

        var field = Field(dimension);
        if (!field.CanFilter) throw new CrudException($"'{field.Name}' cannot be filtered.");
        if (field == _table.IsDisabled) _filtersDisabled = true;
        if (field == _table.IsDeleted) _filtersDeleted = true;

        var raw = node.Operator?.Trim() ?? string.Empty;
        var value = node.Value ?? default;
        if (field.Type == FieldType.Bool && raw.ToLowerInvariant() is "1" or "0" or "true" or "false")
        {
            return $"{field.Sql} = {_cmd.Param(field, raw is "1" || raw.Equals("true", StringComparison.OrdinalIgnoreCase))}";
        }

        var op2 = QueryOperators.Normalize(raw);
        if (op2 is "=" or "<>" && IsNullValue(value)) op2 = op2 == "=" ? "is null" : "is not null";
        if (!QueryOperators.For(field.Type).Contains(op2))
        {
            throw new CrudException($"Operator '{op2}' is not supported for '{field.Name}'.");
        }

        switch (op2)
        {
            case "is null":
                return $"{field.Sql} IS NULL";
            case "is not null":
                return $"{field.Sql} IS NOT NULL";
            case "IN":
            case "NOT IN":
                return InSql(field, value, op2 == "NOT IN");
            case "contains":
            case "starts with":
            case "ends with":
            {
                var text = Scalar(field, value)?.ToString() ?? throw new CrudException($"'{field.Name}' needs a value.");
                if (raw.Equals("like", StringComparison.OrdinalIgnoreCase)) text = text.Trim('%');
                var escaped = EscapeLike(text);
                var pattern = op2 switch
                {
                    "contains" => $"%{escaped}%",
                    "starts with" => $"{escaped}%",
                    _ => $"%{escaped}"
                };
                return $"{field.Sql} LIKE {_cmd.Param(pattern, DbType.String)} ESCAPE '\\'";
            }
            case "between":
            {
                var bounds = List(value);
                if (bounds.Count != 2) throw new CrudException($"'between' on '{field.Name}' needs two values.");
                return $"{field.Sql} BETWEEN {_cmd.Param(field, Required(field, bounds[0]))} AND {_cmd.Param(field, Required(field, bounds[1]))}";
            }
            default:
                return $"{field.Sql} {op2} {_cmd.Param(field, Required(field, value))}";
        }
    }

    private string InSql(FieldMetadata field, JsonElement value, bool negate)
    {
        var items = List(value);
        if (items.Count > _options.MaxInValues) throw new CrudException($"Too many values for '{field.Name}'.");
        var values = new List<object>(items.Count);
        var hasNull = false;
        foreach (var item in items)
        {
            if (IsNullValue(item))
            {
                hasNull = true;
                continue;
            }

            values.Add(Required(field, item));
        }

        var sql = _cmd.In(field, values, negate);
        if (!hasNull) return sql;
        return negate ? $"({sql} AND {field.Sql} IS NOT NULL)" : $"({sql} OR {field.Sql} IS NULL)";
    }

    private string? TimeFrameSql(TimeFrame? frame)
    {
        if (string.IsNullOrWhiteSpace(frame?.Dimension)) return null;
        var field = Field(frame.Dimension);
        if (!field.CanFilter || field.Type is not (FieldType.Date or FieldType.DateTime))
        {
            throw new CrudException($"'{field.Name}' cannot be used as a time frame.");
        }

        var now = DateTime.Now;
        var from = frame.From?.Resolve(false, now);
        var to = frame.To?.Resolve(true, now);
        var parts = new List<string>();
        if (from is { } f) parts.Add($"{field.Sql} >= {_cmd.Param(field, FieldValue.Coerce(field, f))}");
        if (to is { } t) parts.Add($"{field.Sql} <= {_cmd.Param(field, FieldValue.Coerce(field, t))}");
        return parts.Count == 0 ? null : string.Join(" AND ", parts);
    }

    private string? KeywordSql(string? keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword)) return null;
        if (_table.SearchFields.Length == 0) throw new CrudException("Keyword search is not supported.");
        var param = _cmd.Param($"%{EscapeLike(keyword.Trim())}%", DbType.String);
        return $"({string.Join(" OR ", _table.SearchFields.Select(f => $"{f.Sql} LIKE {param} ESCAPE '\\'"))})";
    }

    private string BuildOrder(QueryRequest query)
    {
        var parts = new List<string>();
        var used = new HashSet<FieldMetadata>();
        foreach (var column in SortColumns(query))
        {
            var field = Field(column.Property);
            if (!field.CanSort) throw new CrudException($"'{field.Name}' cannot be sorted.");
            if (used.Add(field)) parts.Add($"{field.Sql} {Direction(column.Method)}");
        }

        if (parts.Count == 0 && _table.Sort is { } sort)
        {
            parts.Add($"CASE WHEN {sort.Sql} IS NULL THEN 1 ELSE 0 END");
            parts.Add(sort.Sql);
        }

        if (!used.Contains(_table.Id)) parts.Add(_table.Id.Sql);
        return string.Join(", ", parts);
    }

    private static IEnumerable<QueryColumn> SortColumns(QueryRequest query)
    {
        if (query.OrderBy is { Count: > 0 }) return query.OrderBy.Where(c => c is not null);
        return ParseSortBy(query.SortBy);
    }

    internal static List<QueryColumn> ParseSortBy(string? sortBy)
    {
        var result = new List<QueryColumn>();
        foreach (var item in LegacyQuery.SplitList(sortBy))
        {
            var desc = item.EndsWith("_desc", StringComparison.OrdinalIgnoreCase);
            result.Add(new QueryColumn { Property = desc ? item[..^5] : item, Method = desc ? "desc" : "asc" });
        }

        return result;
    }

    private static string Direction(string? method) => (method ?? "asc").Trim().ToLowerInvariant() switch
    {
        "" or "asc" => "ASC",
        "desc" => "DESC",
        _ => throw new CrudException($"Unsupported sort direction '{method}'.")
    };

    private (int Skip, int Take) Paging(QueryRequest query)
    {
        var skip = Math.Max(0, query.Skip ?? 0);
        var take = query.Take is > 0 ? query.Take.Value : _options.DefaultTake;
        return (skip, Math.Min(take, _options.MaxTake));
    }

    private FieldMetadata Field(string? name)
    {
        var field = _table.Find(name);
        if (field is null || (field.Hidden && !(field == _table.IsDeleted && _allowDeleted)))
        {
            throw new CrudException($"Unknown field '{name}'.");
        }

        return field;
    }

    private static string IntervalSql(string sql, string? type) => (type ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "hour" => $"CONVERT(char(13), {sql}, 120)",
        "hourofday" => $"DATEPART(HOUR, {sql})",
        "day" => $"CONVERT(char(10), {sql}, 23)",
        "dayofweek" => $"DATEPART(WEEKDAY, {sql})",
        "week" => $"CONCAT(DATEPART(YEAR, {sql}), '-', DATEPART(WEEK, {sql}))",
        "month" => $"CONVERT(char(7), {sql}, 23)",
        "quarter" or "quater" => $"CONCAT(DATEPART(YEAR, {sql}), '-', DATEPART(QUARTER, {sql}))",
        "year" => $"DATEPART(YEAR, {sql})",
        _ => throw new CrudException($"Unsupported interval '{type}'.")
    };

    private static bool IsNullValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => true,
        JsonValueKind.String => string.Equals(value.GetString()?.Trim(), "null", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    private static object? Scalar(FieldMetadata field, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            var items = value.EnumerateArray().ToList();
            if (items.Count != 1) throw new CrudException($"'{field.Name}' needs a single value.");
            value = items[0];
        }

        return FieldValue.FromJson(field, value);
    }

    private static object Required(FieldMetadata field, JsonElement value)
        => Scalar(field, value) ?? throw new CrudException($"'{field.Name}' needs a value.");

    private static List<JsonElement> List(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Array:
                return value.EnumerateArray().ToList();
            case JsonValueKind.String:
                return LegacyQuery.SplitList(value.GetString()).Select(s => JsonSerializer.SerializeToElement(s)).ToList();
            case JsonValueKind.Null or JsonValueKind.Undefined:
                return [];
            default:
                return [value];
        }
    }

    private static string EscapeLike(string text)
        => text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");
}

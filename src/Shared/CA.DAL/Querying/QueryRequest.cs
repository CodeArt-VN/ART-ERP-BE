using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CA.DAL;

/// <summary>Shared query definition used by list and aggregate endpoints.</summary>
public sealed class QueryRequest
{
    /// <summary>Free-text search over the searchable fields.</summary>
    public string? Keyword { get; set; }

    /// <summary>Time range on one date field.</summary>
    public TimeFrame? TimeFrame { get; set; }

    /// <summary>Filter container.</summary>
    public QueryTransform? Transform { get; set; }

    /// <summary>Sort order. <c>Method</c> is <c>asc</c> or <c>desc</c>.</summary>
    public List<QueryColumn>? OrderBy { get; set; }

    /// <summary>Legacy sort list such as <c>[Name,Id_desc]</c>.</summary>
    public string? SortBy { get; set; }

    /// <summary>Rows to skip.</summary>
    public int? Skip { get; set; }

    /// <summary>Rows to return.</summary>
    public int? Take { get; set; }

    /// <summary>Group-by fields for aggregation.</summary>
    public List<QueryColumn>? CompareBy { get; set; }

    /// <summary>Measures for aggregation.</summary>
    public List<QueryColumn>? MeasureBy { get; set; }

    /// <summary>Time bucket for aggregation.</summary>
    public QueryColumn? Interval { get; set; }

    /// <summary>Includes deleted rows when the domain allows it.</summary>
    public bool IncludeDeleted { get; set; }

    /// <summary>Includes disabled rows.</summary>
    public bool IncludeDisabled { get; set; }

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };
}

/// <summary>Filter container.</summary>
public sealed class QueryTransform
{
    /// <summary>Root filter node.</summary>
    public FilterNode? Filter { get; set; }
}

/// <summary>One filter condition or a logical group.</summary>
public sealed class FilterNode
{
    /// <summary>Field name, or <c>logical</c> for a group.</summary>
    public string? Dimension { get; set; }

    /// <summary>Operator, or <c>AND</c>/<c>OR</c> for a group.</summary>
    public string? Operator { get; set; }

    /// <summary>Comparison value.</summary>
    public JsonElement? Value { get; set; }

    /// <summary>Child nodes of a group.</summary>
    public List<FilterNode>? Logicals { get; set; }

    /// <summary>Creates a condition.</summary>
    /// <param name="field">Field name.</param>
    /// <param name="op">Operator.</param>
    /// <param name="value">Value.</param>
    /// <returns>The node.</returns>
    public static FilterNode Where(string field, string op, object? value = null)
        => new() { Dimension = field, Operator = op, Value = JsonSerializer.SerializeToElement(value) };

    /// <summary>Creates a group.</summary>
    /// <param name="op"><c>AND</c> or <c>OR</c>.</param>
    /// <param name="children">Child nodes.</param>
    /// <returns>The node.</returns>
    public static FilterNode Group(string op, params FilterNode[] children)
        => new() { Dimension = "logical", Operator = op, Logicals = [.. children] };
}

/// <summary>Reference to a field used for sorting, grouping or measuring.</summary>
public sealed class QueryColumn
{
    /// <summary>Field name.</summary>
    public string? Property { get; set; }

    /// <summary>Display title of the result column.</summary>
    public string? Title { get; set; }

    /// <summary>Sort direction or aggregate method.</summary>
    public string? Method { get; set; }

    /// <summary>Interval type.</summary>
    public string? Type { get; set; }
}

/// <summary>Time range on one field.</summary>
public sealed class TimeFrame
{
    /// <summary>Date field.</summary>
    public string? Dimension { get; set; }

    /// <summary>Range start.</summary>
    public TimeConfig? From { get; set; }

    /// <summary>Range end.</summary>
    public TimeConfig? To { get; set; }
}

/// <summary>Absolute or relative point in time.</summary>
public sealed class TimeConfig
{
    /// <summary><c>Absolute</c> or <c>Relative</c>.</summary>
    public string? Type { get; set; }

    /// <summary>Whether a relative offset goes into the past.</summary>
    public bool? IsPastDate { get; set; }

    /// <summary><c>Minute</c>, <c>Hour</c>, <c>Day</c>, <c>Week</c>, <c>Month</c> or <c>Year</c>.</summary>
    public string? Period { get; set; }

    /// <summary>Number of periods.</summary>
    public int? Amount { get; set; }

    /// <summary>Absolute value.</summary>
    [JsonConverter(typeof(LenientDateTimeConverter))]
    public DateTime? Value { get; set; }

    /// <summary>Marks an open end of the range.</summary>
    public bool? IsNull { get; set; }

    internal DateTime? Resolve(bool endOfDay, DateTime now)
    {
        if (IsNull == true) return null;
        if (string.Equals(Type, "Absolute", StringComparison.OrdinalIgnoreCase) || (Type is null && Value is not null))
        {
            return Value;
        }

        var date = now;
        var period = Period?.Trim().ToLowerInvariant();
        if (period is not ("hour" or "minute"))
        {
            date = endOfDay ? date.Date.AddDays(1).AddMilliseconds(-1) : date.Date;
        }

        var amount = IsPastDate == true ? -(Amount ?? 0) : Amount ?? 0;
        try
        {
            return period switch
            {
                "minute" => date.AddMinutes(amount),
                "hour" => date.AddHours(amount),
                "day" => date.AddDays(amount),
                "week" => date.AddDays(amount * 7),
                "month" => date.AddMonths(amount),
                "year" => date.AddYears(amount),
                _ => throw new CrudException($"Invalid TimeFrame period '{Period}'.")
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new CrudException("TimeFrame is out of range.");
        }
    }
}

internal sealed class LenientDateTimeConverter : JsonConverter<DateTime?>
{
    public override bool HandleNull => true;

    public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.String) throw new JsonException("Invalid date.");
        var text = reader.GetString();
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date))
        {
            throw new JsonException("Invalid date.");
        }

        if (date.Kind == DateTimeKind.Utc) date = date.ToLocalTime();
        return DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
    }

    public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
    {
        if (value is { } date) writer.WriteStringValue(date);
        else writer.WriteNullValue();
    }
}

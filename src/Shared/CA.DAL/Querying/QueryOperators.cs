namespace CA.DAL;

/// <summary>Allowed filter operators per field type.</summary>
public static class QueryOperators
{
    private static readonly string[] Common = ["=", "<>", "IN", "NOT IN", "is null", "is not null"];
    private static readonly string[] Text = [.. Common, "contains", "starts with", "ends with"];
    private static readonly string[] Range = [.. Common, ">", ">=", "<", "<=", "between"];
    private static readonly string[] Boolean = ["=", "<>", "is null", "is not null"];

    /// <summary>Aggregate methods.</summary>
    public static IReadOnlyList<string> Aggregates { get; } = ["count", "count distinct", "sum", "avg", "min", "max"];

    /// <summary>Interval types.</summary>
    public static IReadOnlyList<string> Intervals { get; } = ["Hour", "HourOfDay", "Day", "DayOfWeek", "Week", "Month", "Quarter", "Year"];

    /// <summary>Operators allowed for a field type.</summary>
    /// <param name="type">Field type.</param>
    /// <returns>Operator codes.</returns>
    public static IReadOnlyList<string> For(FieldType type) => type switch
    {
        FieldType.String => Text,
        FieldType.Bool => Boolean,
        FieldType.Guid => Common,
        FieldType.Binary => [],
        _ => Range
    };

    internal static string Normalize(string? op) => (op ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "=" or "==" or "eq" => "=",
        "<>" or "!=" or "ne" => "<>",
        "in" => "IN",
        "not in" or "notin" => "NOT IN",
        "is null" or "isnull" => "is null",
        "is not null" or "isnotnull" => "is not null",
        "contains" or "like" => "contains",
        "starts with" or "startswith" => "starts with",
        "ends with" or "endswith" => "ends with",
        ">" or "gt" => ">",
        ">=" or "ge" => ">=",
        "<" or "lt" => "<",
        "<=" or "le" => "<=",
        "between" => "between",
        _ => throw new CrudException($"Unsupported operator '{op}'.")
    };
}

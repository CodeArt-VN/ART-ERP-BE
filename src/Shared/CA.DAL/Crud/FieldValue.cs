using System.Globalization;
using System.Text.Json;

namespace CA.DAL;

/// <summary>Converts JSON and string input into typed field values.</summary>
internal static class FieldValue
{
    private static readonly DateTime MinSqlDate = new(1753, 1, 1);

    public static object? FromJson(FieldMetadata field, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return Null(field);
            case JsonValueKind.String:
                return FromString(field, element.GetString());
            case JsonValueKind.True:
            case JsonValueKind.False:
                return FromString(field, element.GetBoolean() ? "true" : "false");
            case JsonValueKind.Number:
                return FromString(field, element.GetRawText());
            default:
                throw Invalid(field);
        }
    }

    public static object? FromString(FieldMetadata field, string? raw)
    {
        if (raw is null) return Null(field);
        if (field.ClrType == typeof(string)) return raw;

        var text = raw.Trim();
        if (text.Length == 0)
        {
            if (field.IsNullable) return null;
            throw Invalid(field);
        }

        try
        {
            var type = field.ClrType;
            var inv = CultureInfo.InvariantCulture;
            if (type.IsEnum)
            {
                var parsed = Enum.Parse(type, text, ignoreCase: true);
                return parsed;
            }
            if (type == typeof(bool))
            {
                return text.ToLowerInvariant() switch
                {
                    "true" or "1" => true,
                    "false" or "0" => false,
                    _ => throw Invalid(field)
                };
            }
            if (type == typeof(char))
            {
                return text.Length == 1 ? text[0] : throw Invalid(field);
            }
            if (field.Type == FieldType.Int)
            {
                var number = decimal.Parse(text, NumberStyles.Float, inv);
                if (number != decimal.Truncate(number)) throw Invalid(field);
                return Convert.ChangeType(number, type, inv);
            }
            if (field.Type == FieldType.Decimal)
            {
                return Convert.ChangeType(text, type, inv);
            }
            if (type == typeof(DateTime))
            {
                var date = DateTime.Parse(text, inv, DateTimeStyles.RoundtripKind);
                if (date.Kind == DateTimeKind.Utc) date = date.ToLocalTime();
                date = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
                if (date < MinSqlDate) throw Invalid(field);
                return field.Type == FieldType.Date ? date.Date : date;
            }
            if (type == typeof(DateOnly))
            {
                return DateOnly.FromDateTime(DateTime.Parse(text, inv, DateTimeStyles.RoundtripKind));
            }
            if (type == typeof(DateTimeOffset))
            {
                return DateTimeOffset.Parse(text, inv);
            }
            if (type == typeof(TimeSpan)) return TimeSpan.Parse(text, inv);
            if (type == typeof(TimeOnly)) return TimeOnly.Parse(text, inv);
            if (type == typeof(Guid)) return Guid.Parse(text);
            if (type == typeof(byte[])) return Convert.FromBase64String(text);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or InvalidCastException)
        {
            throw Invalid(field);
        }

        throw Invalid(field);
    }

    public static object? Coerce(FieldMetadata field, object? value)
    {
        if (value is null) return Null(field);
        if (value is JsonElement element) return FromJson(field, element);
        if (field.ClrType.IsInstanceOfType(value)) return value;
        if (value is DateTime date && field.ClrType == typeof(DateOnly)) return DateOnly.FromDateTime(date);
        return FromString(field, value is IFormattable f ? f.ToString(value is DateTime ? "O" : null, CultureInfo.InvariantCulture) : value.ToString());
    }

    /// <summary>Value shape accepted by Dapper.</summary>
    public static object? ToDb(object? value) => value switch
    {
        Enum e => Convert.ChangeType(e, Enum.GetUnderlyingType(e.GetType()), CultureInfo.InvariantCulture),
        DateOnly d => d.ToDateTime(TimeOnly.MinValue),
        TimeOnly t => t.ToTimeSpan(),
        char c => c.ToString(),
        sbyte s => (short)s,
        ushort u => (int)u,
        uint u => (long)u,
        _ => value
    };

    private static object? Null(FieldMetadata field)
        => field.IsNullable ? null : throw new CrudException($"'{field.Name}' cannot be null.");

    private static CrudException Invalid(FieldMetadata field)
        => new($"Invalid value for '{field.Name}'.");
}

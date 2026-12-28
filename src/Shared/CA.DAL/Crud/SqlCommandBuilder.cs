using System.Data;
using System.Globalization;
using System.Text.Json;
using Dapper;

namespace CA.DAL;

/// <summary>Collects typed SQL parameters while a statement is assembled.</summary>
internal sealed class SqlCommandBuilder
{
    private const int InlineListLimit = 50;
    private int _index;

    public DynamicParameters Parameters { get; } = new();

    public string Param(FieldMetadata field, object? value)
    {
        var name = Next();
        var dbValue = FieldValue.ToDb(value);
        if (field.DbType == DbType.Decimal && dbValue is decimal number)
        {
            Parameters.Add(name, number, DbType.Decimal, precision: 38, scale: Math.Min(number.Scale, (byte)18));
        }
        else
        {
            Parameters.Add(name, dbValue, field.DbType);
        }

        return "@" + name;
    }

    public string Param(object? value, DbType type)
    {
        var name = Next();
        Parameters.Add(name, value, type);
        return "@" + name;
    }

    public string In(FieldMetadata field, IReadOnlyList<object> values, bool negate = false, bool forceJson = false)
    {
        if (values.Count == 0) return negate ? "1 = 1" : "1 = 0";
        var op = negate ? "NOT IN" : "IN";
        if (!forceJson && values.Count <= InlineListLimit)
        {
            return $"{field.Sql} {op} ({string.Join(", ", values.Select(v => Param(field, v)))})";
        }

        var json = JsonSerializer.Serialize(values.Select(v => FieldValue.ToDb(v) switch
        {
            DateTime d => d.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture),
            TimeSpan t => t.ToString("c", CultureInfo.InvariantCulture),
            decimal m => m.ToString(CultureInfo.InvariantCulture),
            var other => other
        }));
        var param = Param(json, DbType.String);
        return $"{field.Sql} {op} (SELECT [v] FROM OPENJSON({param}) WITH ([v] {JsonSqlType(field)} '$'))";
    }

    public void AddRange(object? parameters)
    {
        if (parameters is null) return;
        Parameters.AddDynamicParams(parameters);
    }

    private string Next() => "__p" + _index++;

    private static string JsonSqlType(FieldMetadata field)
    {
        var type = field.ClrType.IsEnum ? Enum.GetUnderlyingType(field.ClrType) : field.ClrType;
        return field.DbType switch
        {
            DbType.Boolean => "BIT",
            DbType.Byte => "TINYINT",
            DbType.Int16 => "SMALLINT",
            DbType.Int32 => "INT",
            DbType.Int64 => "BIGINT",
            DbType.Decimal => "DECIMAL(38, 12)",
            DbType.Double => "FLOAT",
            DbType.Single => "REAL",
            DbType.Date => "DATE",
            DbType.DateTime2 => "DATETIME2",
            DbType.DateTimeOffset => "DATETIMEOFFSET",
            DbType.Time => "TIME",
            DbType.Guid => "UNIQUEIDENTIFIER",
            _ => type == typeof(char) ? "NCHAR(1)" : "NVARCHAR(4000)"
        };
    }
}

/// <summary>Mandatory row filter supplied by a domain. Clients cannot remove it.</summary>
public sealed class CrudScope
{
    internal List<ScopeCondition> Conditions { get; } = [];
    internal List<(string Sql, object? Parameters)> Raw { get; } = [];

    /// <summary>Requires <paramref name="field"/> to equal <paramref name="value"/>.</summary>
    /// <param name="field">Public field name.</param>
    /// <param name="value">Required value, or null for <c>IS NULL</c>.</param>
    /// <returns>The same scope.</returns>
    public CrudScope Equal(string field, object? value)
    {
        Conditions.Add(new ScopeCondition(field, [value], false));
        return this;
    }

    /// <summary>Requires <paramref name="field"/> to be one of <paramref name="values"/>. An empty list matches nothing.</summary>
    /// <typeparam name="TValue">Value type.</typeparam>
    /// <param name="field">Public field name.</param>
    /// <param name="values">Allowed values.</param>
    /// <returns>The same scope.</returns>
    public CrudScope In<TValue>(string field, IEnumerable<TValue> values)
    {
        Conditions.Add(new ScopeCondition(field, values.Cast<object?>().ToArray(), true));
        return this;
    }

    /// <summary>Adds a trusted SQL predicate. The base table is aliased <c>t</c>.</summary>
    /// <param name="sql">SQL predicate with named parameters.</param>
    /// <param name="parameters">Parameters used by <paramref name="sql"/>.</param>
    /// <returns>The same scope.</returns>
    public CrudScope Where(string sql, object? parameters = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        Raw.Add((sql, parameters));
        return this;
    }

    internal static CrudScope? Combine(CrudScope? first, CrudScope? second)
    {
        if (first is null) return second;
        if (second is null) return first;
        var combined = new CrudScope();
        combined.Conditions.AddRange(first.Conditions);
        combined.Conditions.AddRange(second.Conditions);
        combined.Raw.AddRange(first.Raw);
        combined.Raw.AddRange(second.Raw);
        return combined;
    }

    internal sealed record ScopeCondition(string Field, object?[] Values, bool IsList);
}

using System.Text.RegularExpressions;

namespace ART.ERP.DAL;

/// <summary>
/// Quotes SQL Server identifiers after validating them, so table and column names cannot inject SQL.
/// </summary>
public static partial class SqlIdentifier
{
    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeNameRegex();

    /// <summary>
    /// Quotes a simple or schema-qualified name, for example <c>dbo.Orders</c> → <c>[dbo].[Orders]</c>.
    /// </summary>
    public static string Quote(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("SQL identifier is required.", nameof(name));
        }

        var parts = name.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is 0 or > 2)
        {
            throw new ArgumentException($"Invalid SQL identifier '{name}'.", nameof(name));
        }

        return string.Join('.', parts.Select(QuotePart));
    }

    /// <summary>Quotes a single identifier part.</summary>
    public static string QuotePart(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !SafeNameRegex().IsMatch(name))
        {
            throw new ArgumentException($"Invalid SQL identifier '{name}'.", nameof(name));
        }

        return "[" + name + "]";
    }

    /// <summary>Quotes a temp table name such as <c>#Temp_Orders</c>.</summary>
    public static string QuoteTempTable(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name[0] != '#')
        {
            throw new ArgumentException($"Invalid temp table name '{name}'.", nameof(name));
        }

        var inner = name[1..];
        if (!SafeNameRegex().IsMatch(inner))
        {
            throw new ArgumentException($"Invalid temp table name '{name}'.", nameof(name));
        }

        return "[" + name + "]";
    }
}

namespace CA.DAL;

/// <summary>
/// Maps CLR types to SQL Server column types when creating temp tables for bulk operations.
/// </summary>
internal static class SqlClrTypeMap
{
    public static string ToSqlType(Type clrType, bool forKey = false)
    {
        var type = Nullable.GetUnderlyingType(clrType) ?? clrType;
        if (type.IsEnum)
        {
            type = Enum.GetUnderlyingType(type);
        }

        return type switch
        {
            _ when type == typeof(bool) => "BIT",
            _ when type == typeof(byte) => "TINYINT",
            _ when type == typeof(short) => "SMALLINT",
            _ when type == typeof(int) => "INT",
            _ when type == typeof(long) => "BIGINT",
            _ when type == typeof(float) => "REAL",
            _ when type == typeof(double) => "FLOAT",
            _ when type == typeof(decimal) => "DECIMAL(18, 4)",
            _ when type == typeof(Guid) => "UNIQUEIDENTIFIER",
            _ when type == typeof(DateTime) => "DATETIME2",
            _ when type == typeof(DateTimeOffset) => "DATETIMEOFFSET",
            _ when type == typeof(TimeSpan) => "TIME",
            _ when type == typeof(byte[]) => forKey ? "VARBINARY(450)" : "VARBINARY(MAX)",
            _ when type == typeof(string) => forKey ? "NVARCHAR(450)" : "NVARCHAR(MAX)",
            _ when type == typeof(char) => "NCHAR(1)",
            _ => throw new NotSupportedException($"CLR type '{clrType.Name}' is not mapped to a SQL type.")
        };
    }
}

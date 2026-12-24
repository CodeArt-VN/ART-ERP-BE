using System.Collections;
using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace ART.ERP.DAL;

public sealed class SqlDataAccess : IDataAccess
{
    private readonly string _connectionString;

    public SqlDataAccess(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
    }

    public async Task<IReadOnlyList<T>> QueryAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default) where T : class, new()
    {
        await using var connection = new SqlConnection(_connectionString);
        await using var command = CreateCommand(connection, sql, param);
        await connection.OpenAsync(cancellationToken);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var rows = new List<T>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(MapRow<T>(reader));
        }

        return rows;
    }

    public async Task<T?> QueryFirstOrDefaultAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default) where T : class, new()
    {
        var rows = await QueryAsync<T>(sql, param, cancellationToken);
        return rows.Count == 0 ? null : rows[0];
    }

    public async Task<int> ExecuteAsync(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await using var command = CreateCommand(connection, sql, param);
        await connection.OpenAsync(cancellationToken);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<T?> ExecuteScalarAsync<T>(
        string sql,
        object? param = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await using var command = CreateCommand(connection, sql, param);
        await connection.OpenAsync(cancellationToken);
        var value = await command.ExecuteScalarAsync(cancellationToken);
        if (value is null or DBNull)
        {
            return default;
        }

        return (T)Convert.ChangeType(value, typeof(T));
    }

    private static SqlCommand CreateCommand(SqlConnection connection, string sql, object? param)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandType = CommandType.Text;
        AddParameters(command, param);
        return command;
    }

    private static void AddParameters(SqlCommand command, object? param)
    {
        if (param is null)
        {
            return;
        }

        if (param is IDictionary<string, object?> dictionary)
        {
            foreach (var pair in dictionary)
            {
                command.Parameters.AddWithValue(NormalizeName(pair.Key), pair.Value ?? DBNull.Value);
            }

            return;
        }

        if (param is IDictionary nonGeneric)
        {
            foreach (DictionaryEntry entry in nonGeneric)
            {
                var name = Convert.ToString(entry.Key) ?? string.Empty;
                command.Parameters.AddWithValue(NormalizeName(name), entry.Value ?? DBNull.Value);
            }

            return;
        }

        foreach (var property in param.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            command.Parameters.AddWithValue(NormalizeName(property.Name), property.GetValue(param) ?? DBNull.Value);
        }
    }

    private static T MapRow<T>(SqlDataReader reader) where T : class, new()
    {
        var item = new T();
        var properties = typeof(T).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => p.CanWrite)
            .ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < reader.FieldCount; i++)
        {
            var column = reader.GetName(i);
            if (!properties.TryGetValue(column, out var property) || reader.IsDBNull(i))
            {
                continue;
            }

            var raw = reader.GetValue(i);
            var targetType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            var converted = targetType.IsEnum
                ? Enum.ToObject(targetType, raw)
                : Convert.ChangeType(raw, targetType);
            property.SetValue(item, converted);
        }

        return item;
    }

    private static string NormalizeName(string name) =>
        name.StartsWith('@') ? name : "@" + name;
}

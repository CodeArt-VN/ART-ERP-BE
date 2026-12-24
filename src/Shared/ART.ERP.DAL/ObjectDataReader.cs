using System.Collections;
using System.Data;

namespace ART.ERP.DAL;

/// <summary>
/// Wraps <see cref="IEnumerable{T}"/> as <see cref="IDataReader"/> for <c>SqlBulkCopy</c>.
/// Getters are compiled once per type; the per-row loop does not use reflection.
/// </summary>
public sealed class ObjectDataReader<T> : IDataReader
{
    private readonly IReadOnlyList<T> _items;
    private readonly TypeColumnMap _map;
    private int _index = -1;
    private bool _closed;

    /// <summary>
    /// Creates a reader over <paramref name="items"/>. Pass <paramref name="columns"/> to emit an explicit column list.
    /// </summary>
    public ObjectDataReader(IEnumerable<T> items, string[]? columns = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = items as IReadOnlyList<T> ?? items.ToList();
        _map = TypeColumnMap.For(typeof(T), columns);
    }

    public int FieldCount => _map.ColumnNames.Length;

    public int Depth => 0;

    public bool IsClosed => _closed;

    public int RecordsAffected => -1;

    public object this[int i] => GetValue(i);

    public object this[string name] => GetValue(GetOrdinal(name));

    public bool Read()
    {
        ThrowIfClosed();
        if (_index + 1 >= _items.Count)
        {
            return false;
        }

        _index++;
        return true;
    }

    public bool NextResult() => false;

    public void Close() => _closed = true;

    public void Dispose() => Close();

    public string GetName(int i) => _map.ColumnNames[i];

    public int GetOrdinal(string name)
    {
        var index = Array.FindIndex(_map.ColumnNames, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            throw new IndexOutOfRangeException($"Column '{name}' was not found.");
        }

        return index;
    }

    public object GetValue(int i)
    {
        ThrowIfClosed();
        if (_index < 0 || _index >= _items.Count)
        {
            throw new InvalidOperationException("The reader is not on a row.");
        }

        var value = _map.Getters[i](_items[_index]!);
        return value ?? DBNull.Value;
    }

    public int GetValues(object[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var count = Math.Min(values.Length, FieldCount);
        for (var i = 0; i < count; i++)
        {
            values[i] = GetValue(i);
        }

        return count;
    }

    public bool IsDBNull(int i) => GetValue(i) is DBNull;

    public Type GetFieldType(int i) => Nullable.GetUnderlyingType(_map.FieldTypes[i]) ?? _map.FieldTypes[i];

    public string GetDataTypeName(int i) => GetFieldType(i).Name;

    public bool GetBoolean(int i) => Convert.ToBoolean(GetValue(i));

    public byte GetByte(int i) => Convert.ToByte(GetValue(i));

    public long GetBytes(int i, long fieldOffset, byte[]? buffer, int bufferoffset, int length)
        => throw new NotSupportedException();

    public char GetChar(int i) => Convert.ToChar(GetValue(i));

    public long GetChars(int i, long fieldoffset, char[]? buffer, int bufferoffset, int length)
        => throw new NotSupportedException();

    public IDataReader GetData(int i) => throw new NotSupportedException();

    public DateTime GetDateTime(int i) => Convert.ToDateTime(GetValue(i));

    public decimal GetDecimal(int i) => Convert.ToDecimal(GetValue(i));

    public double GetDouble(int i) => Convert.ToDouble(GetValue(i));

    public float GetFloat(int i) => Convert.ToSingle(GetValue(i));

    public Guid GetGuid(int i) => (Guid)GetValue(i);

    public short GetInt16(int i) => Convert.ToInt16(GetValue(i));

    public int GetInt32(int i) => Convert.ToInt32(GetValue(i));

    public long GetInt64(int i) => Convert.ToInt64(GetValue(i));

    public string GetString(int i) => Convert.ToString(GetValue(i)) ?? string.Empty;

    public DataTable? GetSchemaTable() => null;

    public IEnumerator GetEnumerator() => _items.GetEnumerator();

    private void ThrowIfClosed()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
    }
}

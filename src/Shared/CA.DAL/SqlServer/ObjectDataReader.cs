using System.Collections;
using System.Data;

namespace CA.DAL;

/// <summary>
/// Streams rows as <see cref="IDataReader"/> for <c>SqlBulkCopy</c> without buffering the source.
/// Getters are compiled once per type; the per-row loop does not use reflection.
/// </summary>
internal sealed class ObjectDataReader<T> : IDataReader
{
    private readonly IEnumerable<T> _items;
    private readonly IEnumerator<T> _enumerator;
    private readonly TypeColumnMap<T> _map;
    private T _current = default!;
    private bool _onRow;
    private bool _closed;

    public ObjectDataReader(IEnumerable<T> items, TypeColumnMap<T> map)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(map);
        _items = items;
        _enumerator = items.GetEnumerator();
        _map = map;
    }

    public int RowsRead { get; private set; }

    public int FieldCount => _map.ColumnNames.Length;

    public int Depth => 0;

    public bool IsClosed => _closed;

    public int RecordsAffected => -1;

    public object this[int i] => GetValue(i);

    public object this[string name] => GetValue(GetOrdinal(name));

    public bool Read()
    {
        ThrowIfClosed();
        if (!_enumerator.MoveNext())
        {
            _onRow = false;
            return false;
        }

        _current = _enumerator.Current;
        _onRow = true;
        RowsRead++;
        return true;
    }

    public bool NextResult() => false;

    public void Close()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _enumerator.Dispose();
    }

    public void Dispose() => Close();

    public string GetName(int i) => _map.ColumnNames[i];

    public int GetOrdinal(string name)
    {
        if (!_map.Ordinals.TryGetValue(name, out var index))
        {
            throw new IndexOutOfRangeException($"Column '{name}' was not found.");
        }

        return index;
    }

    public object? GetRaw(int i)
    {
        ThrowIfClosed();
        if (!_onRow)
        {
            throw new InvalidOperationException("The reader is not on a row.");
        }

        return _map.Getters[i](_current);
    }

    public object GetValue(int i) => GetRaw(i) ?? DBNull.Value;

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

    public bool IsDBNull(int i) => GetRaw(i) is null;

    public Type GetFieldType(int i) => Nullable.GetUnderlyingType(_map.FieldTypes[i]) ?? _map.FieldTypes[i];

    public string GetDataTypeName(int i) => GetFieldType(i).Name;

    public bool GetBoolean(int i) => Convert.ToBoolean(GetRaw(i));

    public byte GetByte(int i) => Convert.ToByte(GetRaw(i));

    public long GetBytes(int i, long fieldOffset, byte[]? buffer, int bufferoffset, int length)
        => throw new NotSupportedException();

    public char GetChar(int i) => Convert.ToChar(GetRaw(i));

    public long GetChars(int i, long fieldoffset, char[]? buffer, int bufferoffset, int length)
        => throw new NotSupportedException();

    public IDataReader GetData(int i) => throw new NotSupportedException();

    public DateTime GetDateTime(int i) => Convert.ToDateTime(GetRaw(i));

    public decimal GetDecimal(int i) => Convert.ToDecimal(GetRaw(i));

    public double GetDouble(int i) => Convert.ToDouble(GetRaw(i));

    public float GetFloat(int i) => Convert.ToSingle(GetRaw(i));

    public Guid GetGuid(int i) => (Guid)GetRaw(i)!;

    public short GetInt16(int i) => Convert.ToInt16(GetRaw(i));

    public int GetInt32(int i) => Convert.ToInt32(GetRaw(i));

    public long GetInt64(int i) => Convert.ToInt64(GetRaw(i));

    public string GetString(int i) => Convert.ToString(GetRaw(i)) ?? string.Empty;

    public DataTable? GetSchemaTable() => null;

    public IEnumerator GetEnumerator() => _items.GetEnumerator();

    private void ThrowIfClosed()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
    }
}

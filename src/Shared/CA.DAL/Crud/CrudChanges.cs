using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace CA.DAL;

/// <summary>A DTO together with the fields that will be written.</summary>
/// <typeparam name="T">DTO type.</typeparam>
public sealed class CrudChanges<T> where T : class, new()
{
    private readonly TableMetadata<T> _table = TableMetadata<T>.Instance;
    private readonly HashSet<FieldMetadata> _fields = [];

    private CrudChanges(T item, bool isCreate)
    {
        Item = item;
        IsCreate = isCreate;
    }

    /// <summary>The DTO after applying the input.</summary>
    public T Item { get; }

    /// <summary>Whether this is an insert.</summary>
    public bool IsCreate { get; }

    /// <summary>Copy of the row before the patch was applied. Null for inserts.</summary>
    public T? Original { get; private init; }

    /// <summary>The raw JSON input, including fields that are not columns.</summary>
    public JsonElement Body { get; private init; }

    /// <summary>Names of the fields that will be written.</summary>
    public IReadOnlyCollection<string> Fields => _fields.Select(f => f.Name).ToArray();

    internal IEnumerable<FieldMetadata> ChangedFields => _table.WritableFields.Where(_fields.Contains);

    /// <summary>Returns the written fields whose value differs from <see cref="Original"/>. Empty for inserts.</summary>
    /// <returns>The changed fields with their old and new values.</returns>
    public IReadOnlyList<CrudFieldChange> Diff()
    {
        if (Original is null) return [];
        var diff = new List<CrudFieldChange>();
        foreach (var field in ChangedFields)
        {
            var before = field.Get(Original);
            var after = field.Get(Item);
            var same = before is byte[] a && after is byte[] b ? a.AsSpan().SequenceEqual(b) : Equals(before, after);
            if (!same) diff.Add(new CrudFieldChange(field.Name, before, after));
        }

        return diff;
    }

    /// <summary>Whether <paramref name="field"/> will be written.</summary>
    /// <param name="field">Public field name.</param>
    /// <returns>True when the field is part of the write.</returns>
    public bool Has(string field) => _table.Find(field) is { } f && _fields.Contains(f);

    /// <summary>Marks <paramref name="field"/> to be written from <see cref="Item"/>.</summary>
    /// <param name="field">Public field name.</param>
    public void Mark(string field)
    {
        var f = _table.Find(field);
        if (f is null || !f.Writable) throw new InvalidOperationException($"Field '{field}' is not writable.");
        _fields.Add(f);
    }

    /// <summary>Builds insert changes from a JSON object.</summary>
    /// <param name="input">JSON object.</param>
    /// <returns>The changes.</returns>
    public static CrudChanges<T> ForInsert(JsonElement input)
    {
        var changes = new CrudChanges<T>(new T(), isCreate: true) { Body = input };
        changes.Apply(input);
        return changes;
    }

    /// <summary>Builds patch changes from a JSON object on top of an existing row.</summary>
    /// <param name="existing">Current row.</param>
    /// <param name="input">JSON object.</param>
    /// <returns>The changes.</returns>
    public static CrudChanges<T> ForPatch(T existing, JsonElement input)
    {
        var original = new T();
        foreach (var field in TableMetadata<T>.Instance.Fields)
        {
            field.Setter?.Invoke(original, field.Get(existing));
        }

        var changes = new CrudChanges<T>(existing, isCreate: false) { Original = original, Body = input };
        changes.Apply(input);
        return changes;
    }

    /// <summary>Builds insert changes that write every writable field of <paramref name="item"/>.</summary>
    /// <param name="item">DTO to insert.</param>
    /// <returns>The changes.</returns>
    public static CrudChanges<T> ForInsert(T item)
    {
        var changes = new CrudChanges<T>(item, isCreate: true);
        changes._fields.UnionWith(changes._table.WritableFields);
        return changes;
    }

    /// <summary>Runs DataAnnotations on the written fields. Inserts check every writable field.</summary>
    public void Validate()
    {
        var context = new ValidationContext(Item);
        var results = new List<ValidationResult>();
        foreach (var field in IsCreate ? _table.WritableFields : ChangedFields)
        {
            if (field.Validators.Length == 0) continue;
            context.MemberName = field.Name;
            context.DisplayName = field.Label;
            Validator.TryValidateValue(field.Get(Item)!, context, results, field.Validators);
        }

        if (results.Count > 0)
        {
            throw new CrudException(string.Join(" ", results.Select(r => r.ErrorMessage)));
        }
    }

    internal object?[] Snapshot() => _table.WritableFields.Select(f => f.Get(Item)).ToArray();

    internal void MarkModified(object?[] before)
    {
        var fields = _table.WritableFields;
        for (var i = 0; i < fields.Length; i++)
        {
            if (!Equals(before[i], fields[i].Get(Item))) _fields.Add(fields[i]);
        }
    }

    private void Apply(JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object)
        {
            throw new CrudException("Request body must be a JSON object.");
        }

        foreach (var property in input.EnumerateObject())
        {
            var field = _table.Find(property.Name);
            if (field is null || !field.Writable) continue;
            var value = FieldValue.FromJson(field, property.Value);
            if (value is string text) value = text.Trim();
            field.Set(Item, value);
            _fields.Add(field);
        }
    }
}

/// <summary>One field changed by an update.</summary>
/// <param name="Field">Public field name.</param>
/// <param name="Old">Value before the update.</param>
/// <param name="New">Value after the update.</param>
public sealed record CrudFieldChange(string Field, object? Old, object? New);

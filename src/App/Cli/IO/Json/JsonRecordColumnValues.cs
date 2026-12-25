using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO;
using Refedle.Engine.IO.Json;

namespace Refedle.App.Cli.IO.Json;

/// <summary>
/// The column values of one JSON object record, shared by the CLI record readers: the record is read
/// once, and filters and output cells are then served from the recorded value bytes.
/// Only the columns an output column or a filter uses are matched, and reading stops once all of
/// them are found. A class, so that copies of a reader struct see the same record.
/// </summary>
internal sealed class JsonRecordColumnValues
{
    // One per input column that is used; the other two arrays refer to these same objects.
    private readonly UsedColumn[] _usedColumns;
    private readonly UsedColumn[] _outputColumns;
    private readonly ColumnFilter[] _filters;

    public JsonRecordColumnValues(IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema)
    {
        string[] sourceNames = [.. inputColumnNames];

        int[] inputIndexesByOutputIndex = [.. outputSchema.Columns
            .Select(c => Array.IndexOf(sourceNames, c.SourceName) is >= 0 and int index
                ? index
                : throw new UnreachableException($"Output source column '{c.SourceName}' is not an input column."))];

        // Filters whose source column is not an input column are left out.
        FilterSpec[] filters = [.. outputSchema.Filters
            .Where(f => f.SourceColumnIndex >= 0 && f.SourceColumnIndex < sourceNames.Length)];

        // Keyed by input column index, so that every use of one input column shares one object.
        Dictionary<int, UsedColumn> columnsByInputIndex = inputIndexesByOutputIndex
            .Union(filters.Select(static f => f.SourceColumnIndex))
            .ToDictionary(static i => i, i => new UsedColumn(Encoding.UTF8.GetBytes(sourceNames[i])));

        _usedColumns = [.. columnsByInputIndex.Values];
        _outputColumns = [.. inputIndexesByOutputIndex.Select(i => columnsByInputIndex[i])];
        _filters = [.. filters.Select(f => new ColumnFilter(f, columnsByInputIndex[f.SourceColumnIndex]))];
    }

    /// <summary>
    /// Replaces the current record with <paramref name="record"/>.
    /// </summary>
    /// <param name="record">
    /// The bytes of one well-formed JSON object, which must stay unchanged until the next call.
    /// This method does not validate them, and may stop before the end of the object.
    /// </param>
    public void Read(JsonRawBytes record)
    {
        foreach (UsedColumn column in _usedColumns)
        {
            column.Value = default;
        }

        int remaining = _usedColumns.Length;
        if (remaining == 0)
        {
            return;
        }

        Utf8JsonReader reader = new(record.Span);
        reader.Read(); // StartObject

        while (remaining > 0 && reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (ReadPropertyInto(ref reader, record))
            {
                remaining--;
            }
        }
    }

    /// <summary>
    /// Returns whether the current record passes every filter. A filter whose source column is not an
    /// input column is ignored.
    /// </summary>
    public bool EvaluateFilters()
    {
        foreach ((FilterSpec spec, UsedColumn column) in _filters)
        {
            if (column.Value.IsEmpty)
            {
                return false;
            }

            (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractValue(column.Value.Span);

            if (presence != CellPresence.Value)
            {
                return false;
            }

            if (!FilterEvaluator.EvaluateFilter(text.AsSpan(), spec))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gets the current record's cell for an output column. The returned
    /// <see cref="CellData.Value"/> span is valid until the next read on the same buffer.
    /// </summary>
    /// <param name="outputColumnIndex">The index into the output schema's columns.</param>
    /// <param name="valueBuffer">The pooled buffer the decoded value is written into.</param>
    public CellData GetCellData(int outputColumnIndex, PooledValueBuffer valueBuffer)
    {
        JsonRawBytes value = _outputColumns[outputColumnIndex].Value;
        return value.IsEmpty
            ? new CellData([], CellPresence.Missing)
            : JsonObjectCellReader.ReadValue(value, valueBuffer);
    }

    // Consumes one property and returns whether it filled a column.
    // The first occurrence of a duplicated key wins, even when it is null.
    private bool ReadPropertyInto(ref Utf8JsonReader reader, JsonRawBytes record)
    {
        UsedColumn? column = FindUsedColumn(ref reader);
        if (column is null || !column.Value.IsEmpty)
        {
            reader.Skip();
            return false;
        }

        reader.Read();
        column.Value = JsonByteExtractor.ExtractValueBytes(ref reader, record);
        return true;
    }

    private UsedColumn? FindUsedColumn(ref Utf8JsonReader reader)
    {
        foreach (UsedColumn column in _usedColumns)
        {
            if (reader.ValueTextEquals(column.NameUtf8Bytes))
            {
                return column;
            }
        }

        return null;
    }

    private sealed class UsedColumn(byte[] nameUtf8Bytes)
    {
        public byte[] NameUtf8Bytes { get; } = nameUtf8Bytes;

        // The current record's raw value bytes; empty means the record has no such key.
        public JsonRawBytes Value { get; set; }
    }

    private sealed record ColumnFilter(FilterSpec Spec, UsedColumn Column);
}

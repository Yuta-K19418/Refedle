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
    private readonly byte[][] _columnNameUtf8Bytes;
    private readonly int[] _valueIndexByOutputColumn;

    // Filters whose source column is not an input column are left out.
    private readonly FilterSpec[] _filters;
    private readonly int[] _valueIndexByFilter;

    // The current record's raw value bytes per used column; empty means the record has no such key.
    private readonly JsonRawBytes[] _values;

    public JsonRecordColumnValues(IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema)
    {
        string[] sourceNames = [.. inputColumnNames];
        int[] outputSourceIndexes = [.. outputSchema.Columns
            .Select(c => Array.IndexOf(sourceNames, c.SourceName) is >= 0 and int index
                ? index
                : throw new UnreachableException($"Output source column '{c.SourceName}' is not an input column."))];

        _filters = [.. outputSchema.Filters
            .Where(f => f.SourceColumnIndex >= 0 && f.SourceColumnIndex < sourceNames.Length)];

        int[] usedIndexes = [.. outputSourceIndexes.Union(_filters.Select(static f => f.SourceColumnIndex))];
        _columnNameUtf8Bytes = [.. usedIndexes.Select(i => Encoding.UTF8.GetBytes(sourceNames[i]))];
        _valueIndexByOutputColumn = [.. outputSourceIndexes.Select(i => Array.IndexOf(usedIndexes, i))];
        _valueIndexByFilter = [.. _filters.Select(f => Array.IndexOf(usedIndexes, f.SourceColumnIndex))];
        _values = new JsonRawBytes[usedIndexes.Length];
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
        Array.Clear(_values);

        int remaining = _values.Length;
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
        for (int i = 0; i < _filters.Length; i++)
        {
            JsonRawBytes value = _values[_valueIndexByFilter[i]];
            if (value.IsEmpty)
            {
                return false;
            }

            (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractValue(value.Span);

            if (presence != CellPresence.Value)
            {
                return false;
            }

            if (!FilterEvaluator.EvaluateFilter(text.AsSpan(), _filters[i]))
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
        JsonRawBytes value = _values[_valueIndexByOutputColumn[outputColumnIndex]];
        return value.IsEmpty
            ? new CellData([], CellPresence.Missing)
            : JsonObjectCellReader.ReadValue(value, valueBuffer);
    }

    // Consumes one property and returns whether it filled a column.
    // The first occurrence of a duplicated key wins, even when it is null.
    private bool ReadPropertyInto(ref Utf8JsonReader reader, JsonRawBytes record)
    {
        int valueIndex = FindValueIndex(ref reader);
        if (valueIndex < 0 || !_values[valueIndex].IsEmpty)
        {
            reader.Skip();
            return false;
        }

        reader.Read();
        _values[valueIndex] = JsonByteExtractor.ExtractValueBytes(ref reader, record);
        return true;
    }

    private int FindValueIndex(ref Utf8JsonReader reader)
    {
        for (int i = 0; i < _columnNameUtf8Bytes.Length; i++)
        {
            if (reader.ValueTextEquals(_columnNameUtf8Bytes[i]))
            {
                return i;
            }
        }

        return -1;
    }
}

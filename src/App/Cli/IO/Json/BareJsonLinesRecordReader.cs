using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO;
using Refedle.Engine.IO.Json;
using Refedle.Engine.IO.JsonLines;

namespace Refedle.App.Cli.IO.Json;

/// <summary>
/// Straight-line JSON Lines reader: one line per row, no DrillDown. The non-DrillDown arm of
/// the <see cref="JsonLinesRecordReader"/> dispatch struct (ADR-6).
/// Lines that are not exactly one well-formed JSON object are skipped.
/// </summary>
internal struct BareJsonLinesRecordReader : IRecordReader
{
    private readonly byte[][] _inputColumnNameUtf8Bytes;
    private readonly int[] _sourceIndexByOutputColumn;

    // The current row's raw value bytes per input column; empty means the row has no such key.
    // Kept in an array so that copies of this struct see the same row.
    private readonly JsonRawBytes[] _columnValues;
    private readonly IReadOnlyList<FilterSpec> _filters;
    private RowReader? _rowReader;
    private IEnumerator<JsonRawBytes>? _lines;
    private bool _disposed;
    private readonly PooledValueBuffer _valueBuffer;

    // This reader owns rowReader and must dispose it: disposing _lines only ends the
    // enumeration and leaves the RowReader's file mapping open.
    public BareJsonLinesRecordReader(RowReader rowReader, IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema)
    {
        _inputColumnNameUtf8Bytes = [.. inputColumnNames.Select(Encoding.UTF8.GetBytes)];

        string[] sourceNames = [.. inputColumnNames];
        _sourceIndexByOutputColumn = [.. outputSchema.Columns
            .Select(c => Array.IndexOf(sourceNames, c.SourceName) is >= 0 and int index
                ? index
                : throw new UnreachableException($"Output source column '{c.SourceName}' is not an input column."))];

        _columnValues = new JsonRawBytes[sourceNames.Length];
        _filters = outputSchema.Filters;

        // Opened after the column check so a throw leaves no enumerator behind.
        _rowReader = rowReader;
        _lines = rowReader.EnumerateLines(0).GetEnumerator();
        _disposed = false;
        _valueBuffer = new PooledValueBuffer();
    }

    public readonly ValueTask<bool> MoveNextAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        if (_lines is null)
        {
            return new ValueTask<bool>(false);
        }

        while (true)
        {
            // Checked before advancing, so a cancelled call consumes no line and a retry resumes at it.
            ct.ThrowIfCancellationRequested();

            if (!_lines.MoveNext())
            {
                return new ValueTask<bool>(false);
            }

            JsonRawBytes line = _lines.Current;
            if (JsonLineValidator.IsSingleJsonObject(line.Span) && ReadColumnValues(line))
            {
                return new ValueTask<bool>(true);
            }
        }
    }

    public readonly void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(BareJsonLinesRecordReader));
    }

    public readonly bool EvaluateFilters()
    {
        ThrowIfDisposed();

        foreach (FilterSpec filter in _filters)
        {
            int sourceIndex = filter.SourceColumnIndex;
            if (sourceIndex < 0 || sourceIndex >= _columnValues.Length)
            {
                continue;
            }

            JsonRawBytes value = _columnValues[sourceIndex];
            if (value.IsEmpty)
            {
                return false;
            }

            (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractValue(value.Span);

            if (presence != CellPresence.Value)
            {
                return false;
            }

            if (!FilterEvaluator.EvaluateFilter(text.AsSpan(), filter))
            {
                return false;
            }
        }

        return true;
    }

    public readonly CellData GetCellData(int outputColumnIndex)
    {
        ThrowIfDisposed();

        int sourceIndex = _sourceIndexByOutputColumn[outputColumnIndex];
        if (_columnValues[sourceIndex].IsEmpty)
        {
            return new CellData([], CellPresence.Missing);
        }

        return JsonObjectCellReader.ReadValue(_columnValues[sourceIndex], _valueBuffer);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _lines?.Dispose();
        _lines = null;

        _rowReader?.Dispose();
        _rowReader = null;

        _valueBuffer.Dispose();

        _disposed = true;
    }

    private readonly bool ReadColumnValues(JsonRawBytes line)
    {
        Array.Clear(_columnValues);

        try
        {
            Utf8JsonReader reader = new(line.Span);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return false;
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                ReadPropertyInto(ref reader, line);
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // Consumes one property. The first occurrence of a duplicated key wins, even when it is null.
    private readonly void ReadPropertyInto(ref Utf8JsonReader reader, JsonRawBytes line)
    {
        int columnIndex = FindColumnIndex(ref reader);
        if (columnIndex < 0 || !_columnValues[columnIndex].IsEmpty)
        {
            reader.Skip();
            return;
        }

        reader.Read();
        _columnValues[columnIndex] = JsonByteExtractor.ExtractValueBytes(ref reader, line);
    }

    private readonly int FindColumnIndex(ref Utf8JsonReader reader)
    {
        for (int i = 0; i < _inputColumnNameUtf8Bytes.Length; i++)
        {
            if (reader.ValueTextEquals(_inputColumnNameUtf8Bytes[i]))
            {
                return i;
            }
        }

        return -1;
    }
}

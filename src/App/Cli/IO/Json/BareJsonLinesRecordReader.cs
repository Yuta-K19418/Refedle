using System.Text;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO;
using Refedle.Engine.IO.Json;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Utilities;

namespace Refedle.App.Cli.IO.Json;

/// <summary>
/// Straight-line JSON Lines reader: one line per row, no DrillDown. The non-DrillDown arm of
/// the <see cref="JsonLinesRecordReader"/> dispatch struct (ADR-6).
/// </summary>
internal struct BareJsonLinesRecordReader : IRecordReader
{
    private readonly Memory<byte>[] _columnNameUtf8Bytes;
    private readonly Dictionary<int, ReadOnlyMemory<byte>> _filterIndexToNameBytes;
    private readonly IReadOnlyList<FilterSpec> _filters;
    private RowReader? _rowReader;
    private IEnumerator<JsonRawBytes>? _lines;
    private JsonRawBytes _currentLineBytes;
    private bool _disposed;
    private readonly PooledValueBuffer _valueBuffer;

    // This reader owns rowReader and must dispose it: disposing _lines only ends the
    // enumeration and leaves the RowReader's file mapping open.
    public BareJsonLinesRecordReader(RowReader rowReader, IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema)
    {
        _rowReader = rowReader;
        _lines = rowReader.EnumerateLines(0).GetEnumerator();

        _columnNameUtf8Bytes = [.. outputSchema.Columns
            .Select(static c => Encoding.UTF8.GetBytes(c.SourceName).AsMemory())];

        _filterIndexToNameBytes = new Dictionary<int, ReadOnlyMemory<byte>>(inputColumnNames.Count);
        for (int i = 0; i < inputColumnNames.Count; i++)
        {
            _filterIndexToNameBytes[i] = Encoding.UTF8.GetBytes(inputColumnNames[i]).AsMemory();
        }

        _filters = outputSchema.Filters;

        _currentLineBytes = default;
        _disposed = false;
        _valueBuffer = new PooledValueBuffer();
    }

    public ValueTask<bool> MoveNextAsync(CancellationToken ct)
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

            _currentLineBytes = _lines.Current;
            if (_currentLineBytes.IsEmpty || StringUtility.IsWhiteSpace(_currentLineBytes.Span))
            {
                continue;
            }

            return new ValueTask<bool>(true);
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
            if (!_filterIndexToNameBytes.TryGetValue(filter.SourceColumnIndex, out JsonRawBytes sourceColNameBytes))
            {
                continue;
            }

            (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(_currentLineBytes.Span, sourceColNameBytes.Span);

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

        return JsonObjectCellReader.ReadCell(
            _currentLineBytes, _columnNameUtf8Bytes[outputColumnIndex].Span, _valueBuffer);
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
}

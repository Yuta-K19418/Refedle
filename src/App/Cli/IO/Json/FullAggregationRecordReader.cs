using System.Text;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.Json;

namespace Refedle.App.Cli.IO.Json;

/// <summary>
/// Full Aggregation DrillDown record reader: streams the input through
/// <typeparamref name="TBatchSourceReader"/> in bounded batches, extracting each batch's
/// DrillDown rows via <see cref="FullAggregationRowExtractor.ExtractRows"/> and yielding them
/// one at a time — rows are never all held at once, unlike the TUI's FullAggregationScanner
/// (ADR-3). Generic over the batch source so JSON Lines DrillDown (Phase 6) reuses this logic
/// without struct inheritance or boxing.
/// </summary>
internal struct FullAggregationRecordReader<TBatchSourceReader> : IRecordReader
    where TBatchSourceReader : struct, IBatchSourceReader
{
    private const int BatchSize = 1000;

    private TBatchSourceReader _batchSource;
    private readonly IReadOnlyList<KeyPathSegment> _keyPath;
    private readonly Memory<byte>[] _columnNameUtf8Bytes;
    private readonly Dictionary<int, ReadOnlyMemory<byte>> _filterIndexToNameBytes;
    private readonly IReadOnlyList<FilterSpec> _filters;
    private IReadOnlyList<FocusedTableRow> _currentRows;
    private int _rowIndex;
    private JsonRawBytes _currentRowBytes;
    private bool _disposed;
    private readonly PooledValueBuffer _valueBuffer;

    public FullAggregationRecordReader(
        TBatchSourceReader batchSource,
        IReadOnlyList<KeyPathSegment> keyPath,
        IReadOnlyList<string> inputColumnNames,
        BatchOutputSchema outputSchema)
    {
        _batchSource = batchSource;
        _keyPath = keyPath;

        _columnNameUtf8Bytes = [.. outputSchema.Columns
            .Select(static c => Encoding.UTF8.GetBytes(c.SourceName).AsMemory())];

        _filterIndexToNameBytes = new Dictionary<int, ReadOnlyMemory<byte>>(inputColumnNames.Count);
        for (int i = 0; i < inputColumnNames.Count; i++)
        {
            _filterIndexToNameBytes[i] = Encoding.UTF8.GetBytes(inputColumnNames[i]).AsMemory();
        }

        _filters = outputSchema.Filters;

        _currentRows = [];
        _rowIndex = -1;
        _currentRowBytes = default;
        _disposed = false;
        _valueBuffer = new PooledValueBuffer();
    }

    public ValueTask<bool> MoveNextAsync(CancellationToken ct)
    {
        ThrowIfDisposed();

        while (true)
        {
            _rowIndex++;
            if (_rowIndex < _currentRows.Count)
            {
                _currentRowBytes = _currentRows[_rowIndex].Bytes;
                return new ValueTask<bool>(true);
            }

            ct.ThrowIfCancellationRequested();

            IReadOnlyList<JsonRawBytes> recordBatch = _batchSource.ReadNextBatch(BatchSize);
            if (recordBatch.Count == 0)
            {
                return new ValueTask<bool>(false);
            }

            _currentRows = FullAggregationRowExtractor.ExtractRows(recordBatch, _keyPath);
            _rowIndex = -1;
        }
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

            (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(_currentRowBytes.Span, sourceColNameBytes.Span);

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
            _currentRowBytes, _columnNameUtf8Bytes[outputColumnIndex].Span, _valueBuffer);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _batchSource.Dispose();
        _valueBuffer.Dispose();

        _disposed = true;
    }

    private readonly void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(FullAggregationRecordReader<TBatchSourceReader>));
    }
}

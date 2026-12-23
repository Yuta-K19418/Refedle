using System.Globalization;
using System.Text;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.Json;

namespace Refedle.App.Cli.IO.Json;

// Suppressed per line: a GlobalSuppressions entry for the type would also hide its other MA0240 diagnostics.
#pragma warning disable MA0240
/// <summary>
/// Full Aggregation DrillDown record reader: streams the input through
/// <typeparamref name="TBatchSourceReader"/> in bounded batches, extracting each batch's
/// DrillDown records via <see cref="FullAggregationRowExtractor.ExtractRows"/> and yielding them
/// one at a time — records are never all held at once, unlike the TUI's FullAggregationScanner
/// (ADR-3). Generic over the batch source so JSON Lines DrillDown (Phase 6) reuses this logic
/// without struct inheritance or boxing.
/// </summary>
internal partial struct FullAggregationRecordReader<TBatchSourceReader> : IRecordReader
#pragma warning restore MA0240
    where TBatchSourceReader : struct, IBatchSourceReader
{
    private const int BatchSize = 1000;

    private TBatchSourceReader _batchSource;
    private readonly IReadOnlyList<KeyPathSegment> _keyPath;
    private readonly Memory<byte>[] _columnNameUtf8Bytes;
    private readonly Dictionary<int, ReadOnlyMemory<byte>> _filterIndexToNameBytes;
    private readonly IReadOnlyList<FilterSpec> _filters;
    private RecordBatch _recordBatch;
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

        _filterIndexToNameBytes = [with(inputColumnNames.Count)];
        for (int i = 0; i < inputColumnNames.Count; i++)
        {
            _filterIndexToNameBytes[i] = Encoding.UTF8.GetBytes(inputColumnNames[i]).AsMemory();
        }

        _filters = outputSchema.Filters;

        _recordBatch = new RecordBatch([], []);
        _disposed = false;
        _valueBuffer = new PooledValueBuffer();
    }

    public ValueTask<bool> MoveNextAsync(CancellationToken ct)
    {
        ThrowIfDisposed();

        while (!_recordBatch.MoveNext())
        {
            ct.ThrowIfCancellationRequested();

            NumberedRows rows = _batchSource.ReadNextBatch(BatchSize, ct);
            if (rows.RowBytes.Count == 0)
            {
                return new ValueTask<bool>(false);
            }

            // The Engine's "rows" are table rows for the TUI; here they are records to output.
            _recordBatch = new RecordBatch(
                FullAggregationRowExtractor.ExtractRows(rows.RowBytes, _keyPath), rows.RowNumbers);
        }

        return new ValueTask<bool>(true);
    }

    public readonly string CurrentId
    {
        get
        {
            ThrowIfDisposed();
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{_batchSource.RowLabel} {_recordBatch.RowNumber}, item {_recordBatch.Current.ItemNumber}");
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

            (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(_recordBatch.Current.Bytes.Span, sourceColNameBytes.Span);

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
            _recordBatch.Current.Bytes, _columnNameUtf8Bytes[outputColumnIndex].Span, _valueBuffer);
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

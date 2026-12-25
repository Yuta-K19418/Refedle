using System.Globalization;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;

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
    private readonly JsonRecordColumnValues _columnValues;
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

        _columnValues = new JsonRecordColumnValues(inputColumnNames, outputSchema);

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

        // Not validated here: every record is a well-formed object, parsed upstream or synthesized.
        _columnValues.Read(_recordBatch.Current.Bytes);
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
        return _columnValues.EvaluateFilters();
    }

    public readonly CellData GetCellData(int outputColumnIndex)
    {
        ThrowIfDisposed();
        return _columnValues.GetCellData(outputColumnIndex, _valueBuffer);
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

using System.Globalization;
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
/// DrillDown records via <see cref="FullAggregationRowExtractor.ExtractRows"/> and yielding them
/// one at a time — records are never all held at once, unlike the TUI's FullAggregationScanner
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
    private IReadOnlyList<FocusedTableRow> _currentRecords;
    private IReadOnlyList<long> _rowNumbers;
    private int _currentRecordIndex;
    private int _rowPosition;
    private int _itemNumber;
    private JsonRawBytes _currentRecordBytes;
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

        _currentRecords = [];
        _rowNumbers = [];
        _currentRecordIndex = -1;
        _rowPosition = 0;
        _itemNumber = 0;
        _currentRecordBytes = default;
        _disposed = false;
        _valueBuffer = new PooledValueBuffer();
    }

    public ValueTask<bool> MoveNextAsync(CancellationToken ct)
    {
        ThrowIfDisposed();

        while (true)
        {
            _currentRecordIndex++;
            if (_currentRecordIndex < _currentRecords.Count)
            {
                MoveTo(_currentRecords[_currentRecordIndex]);
                return new ValueTask<bool>(true);
            }

            ct.ThrowIfCancellationRequested();

            NumberedRows rows = _batchSource.ReadNextBatch(BatchSize, ct);
            if (rows.RowBytes.Count == 0)
            {
                return new ValueTask<bool>(false);
            }

            // The Engine's "rows" are table rows for the TUI; here they are records to output.
            _currentRecords = FullAggregationRowExtractor.ExtractRows(rows.RowBytes, _keyPath);
            _rowNumbers = rows.RowNumbers;
            _currentRecordIndex = -1;
            _rowPosition = 0;
        }
    }

    public readonly string CurrentId
    {
        get
        {
            ThrowIfDisposed();
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{_batchSource.RowLabel} {_rowNumbers[_rowPosition - 1]}, item {_itemNumber}");
        }
    }

    // A position hash starts with its row's 1-based position within the batch. The records of
    // one row are contiguous and one row never spans batches, so items are counted here.
    private void MoveTo(FocusedTableRow record)
    {
        ReadOnlySpan<char> hash = record.HashValue;
        int separator = hash.IndexOf(':');
        int rowPosition = int.Parse(separator < 0 ? hash : hash[..separator], CultureInfo.InvariantCulture);

        _itemNumber = rowPosition == _rowPosition ? _itemNumber + 1 : 1;
        _rowPosition = rowPosition;
        _currentRecordBytes = record.Bytes;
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

            (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(_currentRecordBytes.Span, sourceColNameBytes.Span);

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
            _currentRecordBytes, _columnNameUtf8Bytes[outputColumnIndex].Span, _valueBuffer);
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

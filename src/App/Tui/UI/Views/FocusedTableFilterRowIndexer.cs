using Refedle.Engine.Filtering;
using Refedle.Engine.IO;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.Json;

namespace Refedle.App.Tui.UI.Views;

/// <summary>
/// In-memory implementation of <see cref="IFilterRowIndexer"/> for DrillDown results backed by
/// fully materialized <see cref="FocusedTableRow"/>s. A spec's <see cref="FilterSpec.SourceColumnIndex"/>
/// indexes the schema column names, so each cell is extracted straight from the row bytes.
/// </summary>
internal sealed class FocusedTableFilterRowIndexer : IFilterRowIndexer
{
    private const int BatchSize = 1000;

    private readonly IReadOnlyList<FocusedTableRow> _rows;
    private readonly IReadOnlyList<byte[]> _columnNamesUtf8;
    private readonly IReadOnlyList<FilterSpec> _filterSpecs;
    private readonly int _revealThreshold;
    private readonly TaskCompletionSource _thresholdReached =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _lock = new();
    private readonly List<int> _matchedRows = [];
    private readonly ScanProgressThrottle _progressThrottle = new();

    internal FocusedTableFilterRowIndexer(
        IReadOnlyList<FocusedTableRow> rows,
        IReadOnlyList<byte[]> columnNamesUtf8,
        IReadOnlyList<FilterSpec> filterSpecs,
        int revealThreshold)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(columnNamesUtf8);
        ArgumentNullException.ThrowIfNull(filterSpecs);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(revealThreshold);

        _rows = rows;
        _columnNamesUtf8 = columnNamesUtf8;
        _filterSpecs = filterSpecs;
        _revealThreshold = revealThreshold;
    }

    /// <summary>
    /// Raised on the scanning task with the scan position as <c>(scannedRows, totalRows)</c>.
    /// Throttled by <see cref="ScanProgressThrottle"/> while the scan runs; the final batch always
    /// raises it with the full row count, so completion observers see the final state.
    /// </summary>
    public event Action<int, int>? ProgressChanged;

    /// <summary>
    /// Completes the moment the matched-row count reaches the reveal threshold, mid-scan.
    /// Canceled when <see cref="BuildIndexAsync"/> ends first (success, fault, or cancellation),
    /// so awaiting it via <c>Task.WhenAny</c> never hangs or leaks the cancellation.
    /// </summary>
    public Task ThresholdReached => _thresholdReached.Task;

    /// <inheritdoc/>
    public int TotalMatchedRows
    {
        get
        {
            lock (_lock)
            {
                return _matchedRows.Count;
            }
        }
    }

    /// <inheritdoc/>
    public int GetSourceRow(int filteredRow)
    {
        lock (_lock)
        {
            if (filteredRow < 0 || filteredRow >= _matchedRows.Count)
            {
                return -1;
            }

            return _matchedRows[filteredRow];
        }
    }

    /// <inheritdoc/>
    public async Task BuildIndexAsync(CancellationToken ct)
    {
        try
        {
            int totalRows = _rows.Count;
            await ScanBatchesAsync(totalRows, ct).ConfigureAwait(false);

            // The final check also covers the empty source, where the loop body never runs.
            ct.ThrowIfCancellationRequested();
        }
        finally
        {
            // A scan that never reached the threshold must not leave its wait pending,
            // whatever way it ended; after TrySetResult this cancel is a no-op.
            _thresholdReached.TrySetCanceled(ct);
        }
    }

    private async Task ScanBatchesAsync(int totalRows, CancellationToken ct)
    {
        for (int batchStart = 0; batchStart < totalRows; batchStart += BatchSize)
        {
            ct.ThrowIfCancellationRequested();
            int batchEnd = Math.Min(batchStart + BatchSize, totalRows);
            await ScanBatchAsync(batchStart, batchEnd, totalRows, ct).ConfigureAwait(false);
        }
    }

    private async Task ScanBatchAsync(int batchStart, int batchEnd, int totalRows, CancellationToken ct)
    {
        for (int row = batchStart; row < batchEnd; row++)
        {
            RecordRowIfMatch(row);
        }

        await Task.Yield();
        // Re-check after the async hop: a canceled scan must not report a further position.
        ct.ThrowIfCancellationRequested();
        OnProgressChanged(batchEnd, totalRows);
    }

    private void RecordRowIfMatch(int row)
    {
        if (!MatchesAllFilters(row))
        {
            return;
        }

        lock (_lock)
        {
            _matchedRows.Add(row);
            SignalThresholdIfReached();
        }
    }

    private void SignalThresholdIfReached()
    {
        if (_matchedRows.Count < _revealThreshold)
        {
            return;
        }

        _thresholdReached.TrySetResult();
    }

    private void OnProgressChanged(int scannedRows, int totalRows)
    {
        if (!_progressThrottle.ShouldNotify(scannedRows, totalRows))
        {
            return;
        }

        ProgressChanged?.Invoke(scannedRows, totalRows);
    }

    private bool MatchesAllFilters(int row)
    {
        foreach (FilterSpec spec in _filterSpecs)
        {
            // An empty name is a valid JSON property name, so it is looked up like any other.
            (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(
                _rows[row].Bytes.Span,
                _columnNamesUtf8[spec.SourceColumnIndex]);

            // Excluded whatever the operator is, as in batch evaluation.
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
}

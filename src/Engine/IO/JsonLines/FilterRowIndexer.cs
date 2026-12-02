using Refedle.Engine.Filtering;
using Refedle.Engine.IO.Json;

namespace Refedle.Engine.IO.JsonLines;

/// <summary>
/// JSON Lines-specific implementation of <see cref="IFilterRowIndexer"/>.
/// Uses <see cref="RowIndexer"/> for row checkpoints and a dedicated
/// <see cref="RowReader"/> (separate from the display cache) for sequential
/// row scanning, limiting total file I/O to approximately one full pass.
/// </summary>
public sealed class FilterRowIndexer : IFilterRowIndexer
{
    private readonly IRowIndexer _indexer;
    private readonly string _filePath;
    private readonly IReadOnlyList<byte[]> _columnNamesUtf8;
    private readonly IReadOnlyList<FilterSpec> _filterSpecs;
    private readonly Lock _lock = new();
    private readonly List<int> _matchedRows = [];
    private int _totalMatchedRows;
    private readonly ScanProgressThrottle _progressThrottle = new();

    /// <summary>
    /// Initializes a new instance of <see cref="FilterRowIndexer"/>.
    /// </summary>
    /// <param name="indexer">Completed row indexer for the JSON Lines source file.</param>
    /// <param name="filePath">Path to the JSON Lines source file.</param>
    /// <param name="columnNamesUtf8">UTF-8 encoded column names for <see cref="JsonObjectCellExtractor"/> lookups.</param>
    /// <param name="filterSpecs">Resolved filter specifications to apply.</param>
    public FilterRowIndexer(
        IRowIndexer indexer,
        string filePath,
        IReadOnlyList<byte[]> columnNamesUtf8,
        IReadOnlyList<FilterSpec> filterSpecs
    )
    {
        ArgumentNullException.ThrowIfNull(indexer);
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        ArgumentNullException.ThrowIfNull(columnNamesUtf8);
        ArgumentNullException.ThrowIfNull(filterSpecs);
        _indexer = indexer;
        _filePath = filePath;
        _columnNamesUtf8 = columnNamesUtf8;
        _filterSpecs = filterSpecs;
    }

    /// <summary>
    /// Raised on the scanning task with the scan position as <c>(scannedRows, totalRows)</c>.
    /// Throttled by <see cref="ScanProgressThrottle"/> while the scan runs; the final batch always
    /// raises it with the full row count, so completion observers see the final state.
    /// </summary>
    public event Action<int, int>? ProgressChanged;

    /// <inheritdoc/>
    public int TotalMatchedRows
    {
        get
        {
            lock (_lock)
            {
                return _totalMatchedRows;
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
        int totalRows = (int)_indexer.TotalRows;

        if (totalRows <= 0)
        {
            return;
        }

        using RowReader reader = new(_filePath);

        const int batchSize = 1000;
        int processed = 0;
        int sourceRow = 0;

        while (processed < totalRows)
        {
            ct.ThrowIfCancellationRequested();

            int rowsToRead = Math.Min(batchSize, totalRows - processed);
            (long byteOffset, int rowOffset) = _indexer.GetCheckPoint(sourceRow);
            IReadOnlyList<JsonRawBytes> lines = reader.ReadLines(byteOffset, rowOffset, rowsToRead);

            if (lines.Count == 0)
            {
                break;
            }

            for (int i = 0; i < lines.Count; i++)
            {
                if (MatchesAllFilters(lines[i].Span))
                {
                    lock (_lock)
                    {
                        _matchedRows.Add(sourceRow + i);
                        _totalMatchedRows++;
                    }
                }
            }

            processed += lines.Count;
            sourceRow += lines.Count;

            await Task.Yield();
            // Re-check after the async hop: a canceled scan must not report a further position.
            ct.ThrowIfCancellationRequested();
            OnProgressChanged(processed, totalRows);
        }
    }

    private void OnProgressChanged(int scannedRows, int totalRows)
    {
        if (!_progressThrottle.ShouldNotify(scannedRows, totalRows))
        {
            return;
        }

        ProgressChanged?.Invoke(scannedRows, totalRows);
    }

    private bool MatchesAllFilters(ReadOnlySpan<byte> lineBytes)
    {
        foreach (FilterSpec spec in _filterSpecs)
        {
            int colIdx = spec.SourceColumnIndex;
            ReadOnlySpan<byte> colNameUtf8 =
                colIdx < _columnNamesUtf8.Count ? _columnNamesUtf8[colIdx].AsSpan() : ReadOnlySpan<byte>.Empty;
            string cellValue = colNameUtf8.IsEmpty
                ? string.Empty
                : JsonObjectCellExtractor.ExtractCell(lineBytes, colNameUtf8);

            // Excluded whatever the operator is, as in batch evaluation. The match is textual,
            // so a real "<null>" or "<error>" string is excluded too.
            if (string.Equals(cellValue, JsonObjectCellExtractor.NullValue, StringComparison.Ordinal)
                || string.Equals(cellValue, JsonObjectCellExtractor.ErrorValue, StringComparison.Ordinal))
            {
                return false;
            }

            if (!FilterEvaluator.EvaluateFilter(cellValue, spec))
            {
                return false;
            }
        }

        return true;
    }
}

using System.Globalization;
using nietras.SeparatedValues;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO;

namespace Refedle.App.Cli.IO.Csv;

internal struct CsvRecordReader : IRecordReader
{
    private readonly int[] _outputToSourceIndexMap;
    private readonly IReadOnlyList<FilterSpec> _filters;
    private SepReader? _reader;
    private bool _disposed;

    /// <param name="reader">Sep reader over the input file.</param>
    /// <param name="inputColumnNames">
    /// Resolved column names in file column order. Used instead of the raw header, which
    /// does not carry the names given to blank header cells.
    /// </param>
    /// <param name="outputSchema">Columns and filters to apply.</param>
    public CsvRecordReader(
        SepReader reader,
        IReadOnlyList<string> inputColumnNames,
        BatchOutputSchema outputSchema)
    {
        _reader = reader;

        Dictionary<string, int> sourceNameToIndex = [with(StringComparer.Ordinal)];
        for (int i = 0; i < inputColumnNames.Count; i++)
        {
            sourceNameToIndex[inputColumnNames[i]] = i;
        }

        _outputToSourceIndexMap = new int[outputSchema.Columns.Count];
        for (int i = 0; i < outputSchema.Columns.Count; i++)
        {
            BatchOutputColumn col = outputSchema.Columns[i];
            _outputToSourceIndexMap[i] = sourceNameToIndex.TryGetValue(col.SourceName, out int idx) ? idx : -1;
        }

        _filters = outputSchema.Filters;
        _disposed = false;
    }

    public readonly ValueTask<bool> MoveNextAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        if (_reader is null)
        {
            return new ValueTask<bool>(false);
        }

        return _reader.MoveNextAsync(ct);
    }

    // Sep counts the header as row 0, so its row index is the 1-based data row number.
    public readonly string CurrentId
    {
        get
        {
            ThrowIfDisposed();
            return string.Create(CultureInfo.InvariantCulture, $"Row {_reader?.Current.RowIndex}");
        }
    }

    public readonly void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(CsvRecordReader));
    }

    public readonly bool EvaluateFilters()
    {
        ThrowIfDisposed();
        if (_reader is null)
        {
            return false;
        }

        // Current is stable for the lifetime of a row; cache it to avoid re-reading
        // the property (and a defensive struct copy) once per filter on the hot path.
        SepReader.Row current = _reader.Current;
        foreach (FilterSpec filter in _filters)
        {
            if (filter.SourceColumnIndex >= current.ColCount)
            {
                return false;
            }

            ReadOnlySpan<char> valueSpan = current[filter.SourceColumnIndex].Span;
            if (!FilterEvaluator.EvaluateFilter(valueSpan, filter))
            {
                return false;
            }
        }

        return true;
    }

    public readonly CellData GetCellData(int outputColumnIndex)
    {
        ThrowIfDisposed();
        if (_reader is null)
        {
            return new CellData([], CellPresence.Value);
        }

        int sourceIndex = _outputToSourceIndexMap[outputColumnIndex];
        ReadOnlySpan<char> value = sourceIndex < 0 ? [] : _reader.Current[sourceIndex].Span;
        return new CellData(value, CellPresence.Value, CellEncodingClassifier.Classify(value));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _reader?.Dispose();
        _reader = null;
        _disposed = true;
    }
}

using System.Globalization;
using Refedle.Engine;

namespace Refedle.App.Cli.IO.Json;

/// <summary>
/// Single DrillDown record reader for JSON Object input: wraps the child rows the factory
/// already resolved in memory via <see cref="Engine.IO.DrillDown.KeyPathNodeResolver"/> and
/// <see cref="Engine.IO.DrillDown.DrillDownSchemaExtractor"/> (ADR-4 — a Single DrillDown
/// node is bounded, so no streaming infrastructure is needed). No further I/O happens.
/// </summary>
internal struct JsonObjectRecordReader : IRecordReader
{
    private readonly IReadOnlyList<JsonRawBytes> _rows;
    private readonly JsonRecordColumnValues _columnValues;
    private int _rowIndex;
    private bool _disposed;
    private readonly PooledValueBuffer _valueBuffer;

    public JsonObjectRecordReader(
        IReadOnlyList<JsonRawBytes> rows,
        IReadOnlyList<string> inputColumnNames,
        BatchOutputSchema outputSchema)
    {
        _rows = rows;

        _columnValues = new JsonRecordColumnValues(inputColumnNames, outputSchema);

        _rowIndex = -1;
        _disposed = false;
        _valueBuffer = new PooledValueBuffer();
    }

    public ValueTask<bool> MoveNextAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        ct.ThrowIfCancellationRequested();

        _rowIndex++;
        if (_rowIndex >= _rows.Count)
        {
            return new ValueTask<bool>(false);
        }

        // Not validated here: every record is a well-formed object taken out by DrillDownSchemaExtractor.
        _columnValues.Read(_rows[_rowIndex]);
        return new ValueTask<bool>(true);
    }

    public readonly string CurrentId
    {
        get
        {
            ThrowIfDisposed();
            return string.Create(CultureInfo.InvariantCulture, $"Item {_rowIndex + 1}");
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

        _valueBuffer.Dispose();

        _disposed = true;
    }

    private readonly void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(JsonObjectRecordReader));
    }
}

using System.Globalization;
using Refedle.App.Cli.Commands.Apply;
using Refedle.Engine;
using Refedle.Engine.IO.JsonLines;

namespace Refedle.App.Cli.IO.Json;

/// <summary>
/// Straight-line JSON Lines reader: one line per row, no DrillDown. The non-DrillDown arm of
/// the <see cref="JsonLinesRecordReader"/> dispatch struct (ADR-6).
/// Lines that are not exactly one well-formed JSON object are skipped and recorded as such.
/// </summary>
internal struct BareJsonLinesRecordReader : IRecordReader
{
    private readonly JsonRecordColumnValues _columnValues;
    private RowReader? _rowReader;
    private readonly IssueCollector _collector;

    // Also holds the current line number, so that copies of this struct see the same one.
    private IEnumerator<NumberedRow>? _lines;
    private bool _disposed;
    private readonly PooledValueBuffer _valueBuffer;

    // This reader owns rowReader and must dispose it: disposing _lines only ends the
    // enumeration and leaves the RowReader's file mapping open.
    public BareJsonLinesRecordReader(RowReader rowReader, IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema, IssueCollector collector)
    {
        _columnValues = new JsonRecordColumnValues(inputColumnNames, outputSchema);
        _collector = collector;

        // Opened after the column check so a throw leaves no enumerator behind.
        _rowReader = rowReader;
        _lines = NumberedRow.Enumerate(rowReader.EnumerateLines(0)).GetEnumerator();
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

            NumberedRow line = _lines.Current;
            if (ReadColumnValues(line.Bytes))
            {
                return new ValueTask<bool>(true);
            }

            RecordSkippedLine(line);
        }
    }

    public readonly string CurrentId
    {
        get
        {
            ThrowIfDisposed();
            return string.Create(CultureInfo.InvariantCulture, $"Line {_lines?.Current.Number}");
        }
    }

    private readonly void RecordSkippedLine(NumberedRow line) =>
        _collector.AddSkippedLine(
            line.Number,
            JsonLineValidator.IsSingleJsonValue(line.Bytes.Span)
                ? RowIssue.NotJsonObjectReason
                : RowIssue.BlankOrInvalidJsonReason);

    public readonly void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(BareJsonLinesRecordReader));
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

        _lines?.Dispose();
        _lines = null;

        _rowReader?.Dispose();
        _rowReader = null;

        _valueBuffer.Dispose();

        _disposed = true;
    }

    private readonly bool ReadColumnValues(JsonRawBytes line)
    {
        if (!JsonLineValidator.IsSingleJsonObject(line.Span))
        {
            return false;
        }

        _columnValues.Read(line);
        return true;
    }
}

using Refedle.App.Cli.Commands.Apply;
using Refedle.Engine.IO.JsonLines;

namespace Refedle.App.Cli.IO.Json;

/// <summary>
/// Adapts <see cref="RowReader"/> to <see cref="IBatchSourceReader"/> for JSON Lines DrillDown,
/// reading forward through <see cref="RowReader.EnumerateLines"/>. Blank and malformed lines
/// are left out of the batches and recorded as skipped. A ReadNextBatch after Dispose throws
/// <see cref="ObjectDisposedException"/>.
/// </summary>
internal struct JsonLinesBatchSourceReader : IBatchSourceReader
{
    private readonly RowReader _reader;
    private readonly IEnumerator<NumberedRow> _lines;
    private readonly IssueCollector _collector;
    private bool _disposed;

    public JsonLinesBatchSourceReader(RowReader reader, IssueCollector collector)
    {
        _reader = reader;
        _lines = NumberedRow.Enumerate(reader.EnumerateLines(0)).GetEnumerator();
        _collector = collector;
        _disposed = false;
    }

    public readonly string RowLabel => "Line";

    public readonly NumberedRows ReadNextBatch(int fetch, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(JsonLinesBatchSourceReader));
        ArgumentOutOfRangeException.ThrowIfNegative(fetch);

        using IEnumerator<NumberedRow> validLines = ValidLines(_lines, _collector, ct);
        return EnumeratorBatchReader.ReadNext(validLines, fetch);
    }

    // Built per call so that this call's token reaches every skipped line. The underlying
    // enumerator stays open, so the next call continues where this one stopped.
    private static IEnumerator<NumberedRow> ValidLines(
        IEnumerator<NumberedRow> lines,
        IssueCollector collector,
        CancellationToken ct)
    {
        while (true)
        {
            // Checked before advancing, the end of the source included, so a long malformed
            // run cannot outlast a cancellation.
            ct.ThrowIfCancellationRequested();

            if (!lines.MoveNext())
            {
                yield break;
            }

            NumberedRow line = lines.Current;
            if (!JsonLineValidator.IsSingleJsonValue(line.Bytes.Span))
            {
                collector.AddSkippedLine(line.Number, RowIssue.BlankOrInvalidJsonReason);
                continue;
            }

            yield return line;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _lines.Dispose();
        _reader.Dispose();
        _disposed = true;
    }
}

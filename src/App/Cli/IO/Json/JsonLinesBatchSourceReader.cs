using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonLines;

namespace Refedle.App.Cli.IO.Json;

/// <summary>
/// Adapts <see cref="RowReader"/> to <see cref="IBatchSourceReader"/> for JSON Lines DrillDown,
/// reading forward through <see cref="RowReader.EnumerateLines"/>. A ReadNextBatch after
/// Dispose throws <see cref="ObjectDisposedException"/>.
/// </summary>
internal struct JsonLinesBatchSourceReader : IBatchSourceReader
{
    private readonly RowReader _reader;
    private readonly IEnumerator<JsonRawBytes> _lines;
    private bool _disposed;

    public JsonLinesBatchSourceReader(RowReader reader)
    {
        _reader = reader;
        _lines = reader.EnumerateLines(0).GetEnumerator();
        _disposed = false;
    }

    public readonly IReadOnlyList<JsonRawBytes> ReadNextBatch(int fetch, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(JsonLinesBatchSourceReader));

        // Filtered per call so that this call's token reaches every skipped line.
        using IEnumerator<JsonRawBytes> validLines =
            InvalidLineFilter.SkipInvalidLines(Remaining(_lines), ct).GetEnumerator();
        return EnumeratorBatchReader.ReadNext(validLines, fetch);
    }

    // Leaves the underlying enumerator open, so the next call continues where this one stopped.
    private static IEnumerable<JsonRawBytes> Remaining(IEnumerator<JsonRawBytes> lines)
    {
        while (lines.MoveNext())
        {
            yield return lines.Current;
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

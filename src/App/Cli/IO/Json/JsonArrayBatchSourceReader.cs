using Refedle.Engine.IO.JsonArray;

namespace Refedle.App.Cli.IO.Json;

/// <summary>
/// Adapts <see cref="ElementReader"/> to <see cref="IBatchSourceReader"/> for JSON Array input,
/// reading forward through <see cref="ElementReader.EnumerateElements"/>. A ReadNextBatch after
/// Dispose throws <see cref="ObjectDisposedException"/>.
/// </summary>
internal struct JsonArrayBatchSourceReader : IBatchSourceReader
{
    private readonly ElementReader _reader;
    private readonly IEnumerator<NumberedRow> _elements;
    private bool _disposed;

    public JsonArrayBatchSourceReader(ElementReader reader)
    {
        _reader = reader;
        _elements = NumberedRow.Enumerate(reader.EnumerateElements()).GetEnumerator();
        _disposed = false;
    }

    public readonly string RowLabel => "Element";

    public readonly NumberedRows ReadNextBatch(int fetch, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(JsonArrayBatchSourceReader));

        return EnumeratorBatchReader.ReadNext(_elements, fetch);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _elements.Dispose();
        _reader.Dispose();
        _disposed = true;
    }
}

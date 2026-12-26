using System.Text.Encodings.Web;
using System.Text.Json;
using Refedle.Engine;

namespace Refedle.App.Cli.IO.Json;

internal struct JsonLinesRecordWriter : IRecordWriter
{
    private const int InitialBufferSize = 1024 * 64; // 64 KB
    private readonly BatchOutputSchema _outputSchema;
    private readonly Stream _stream;
    private readonly PooledBufferWriter _bufferWriter;
    private readonly Utf8JsonWriter _jsonWriter;
    private bool _disposed;

    public JsonLinesRecordWriter(Stream stream, BatchOutputSchema outputSchema)
    {
        _stream = stream;
        _outputSchema = outputSchema;
        _bufferWriter = new(InitialBufferSize);
        try
        {
            _jsonWriter = new(_bufferWriter, new() { SkipValidation = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        }
        catch
        {
            _bufferWriter.Dispose();
            throw;
        }

        _disposed = false;
    }

    public readonly ValueTask WriteHeaderAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        return default;
    }

    public readonly ValueTask WriteStartRecordAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        _bufferWriter.Clear();
        _jsonWriter.Reset();
        _jsonWriter.WriteStartObject();
        return default;
    }

    public readonly void WriteCellData(int outputColumnIndex, CellData cell)
    {
        ThrowIfDisposed();
        JsonCellWriter.WriteCellData(_jsonWriter, _outputSchema, outputColumnIndex, cell);
    }

    public readonly async ValueTask WriteEndRecordAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        _jsonWriter.WriteEndObject();

        _jsonWriter.Flush();

        // Add newline (using \n as standard for JSONL across platforms)
        Span<byte> span = _bufferWriter.GetSpan(1);
        span[0] = (byte)'\n';
        _bufferWriter.Advance(1);

        // Write to stream
        JsonRawBytes memory = _bufferWriter.WrittenMemory;
        if (memory.Length > 0)
        {
            await _stream.WriteAsync(memory, ct).ConfigureAwait(false);
        }
    }

    // JSON Lines has no closing frame — each line is a self-contained document.
    public readonly ValueTask WriteFooterAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        return default;
    }

    public readonly async ValueTask FlushAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        await _stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public readonly void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(JsonLinesRecordWriter));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _jsonWriter.Dispose();
        _bufferWriter.Dispose();
        _stream.Dispose();
    }
}

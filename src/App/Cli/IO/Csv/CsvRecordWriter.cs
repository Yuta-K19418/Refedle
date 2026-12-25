using System.Buffers;
using Refedle.Engine;
using Refedle.Engine.IO;

namespace Refedle.App.Cli.IO.Csv;

internal struct CsvRecordWriter : IRecordWriter
{
    private const int InitialBufferSize = 1024 * 64; // 64 KB
    private readonly BatchOutputSchema _outputSchema;
    private Stream? _stream;
    private PooledBufferWriter? _bufferWriter;
    private bool _disposed;

    public CsvRecordWriter(Stream stream, BatchOutputSchema outputSchema)
    {
        _stream = stream;
        _outputSchema = outputSchema;
        _bufferWriter = new(InitialBufferSize);
        _disposed = false;
    }

    public readonly async ValueTask WriteHeaderAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        if (_bufferWriter is null)
        {
            return;
        }

        _bufferWriter.Clear();
        for (int i = 0; i < _outputSchema.Columns.Count; i++)
        {
            WriteSeparator(_bufferWriter, i);
            CsvEscaper.WriteCsvValue(_outputSchema.Columns[i].OutputName, _bufferWriter);
        }

        await WriteLineAsync(ct).ConfigureAwait(false);
    }

    public readonly ValueTask WriteStartRecordAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        _bufferWriter?.Clear();
        return default;
    }

    public readonly void WriteCellData(int outputColumnIndex, CellData cell)
    {
        ThrowIfDisposed();
        if (_bufferWriter is null)
        {
            return;
        }

        WriteSeparator(_bufferWriter, outputColumnIndex);
        if (cell.Presence != CellPresence.Value)
        {
            return;
        }

        CsvEscaper.WriteCsvValue(cell.Value, _bufferWriter);
    }

    public readonly async ValueTask WriteEndRecordAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        await WriteLineAsync(ct).ConfigureAwait(false);
    }

    // CSV has no closing frame.
    public readonly ValueTask WriteFooterAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        return default;
    }

    public readonly async ValueTask FlushAsync(CancellationToken ct)
    {
        ThrowIfDisposed();
        if (_stream is null)
        {
            return;
        }

        await _stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public readonly void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, typeof(CsvRecordWriter));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _bufferWriter?.Dispose();
        _bufferWriter = null;
        _stream?.Dispose();
        _stream = null;
        _disposed = true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _bufferWriter?.Dispose();
        _bufferWriter = null;
        if (_stream is not null)
        {
            await _stream.DisposeAsync().ConfigureAwait(false);
            _stream = null;
        }

        _disposed = true;
    }

    private static void WriteSeparator(PooledBufferWriter bufferWriter, int columnIndex)
    {
        if (columnIndex > 0)
        {
            bufferWriter.Write(","u8);
        }
    }

    // The line ending is always "\n" so batch output is byte-identical regardless of the host OS.
    private readonly async ValueTask WriteLineAsync(CancellationToken ct)
    {
        if (_stream is null || _bufferWriter is null)
        {
            return;
        }

        _bufferWriter.Write("\n"u8);
        await _stream.WriteAsync(_bufferWriter.WrittenMemory, ct).ConfigureAwait(false);
    }
}

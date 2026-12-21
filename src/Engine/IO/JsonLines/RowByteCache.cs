namespace Refedle.Engine.IO.JsonLines;

/// <summary>
/// Manages a sliding window LRU cache of JSON line bytes for efficient virtual scrolling.
/// Each line is validated once, when it is loaded into the cache.
/// </summary>
public sealed class RowByteCache : SlidingWindowLruCache<TableRow>, IDisposable
{
    private readonly RowReader _reader;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="RowByteCache"/> class.
    /// </summary>
    public RowByteCache(
        IRowIndexer indexer,
        int capacity = 200,
        int prefetchWindow = 20)
        : base(indexer, capacity, prefetchWindow)
    {
        _reader = new(indexer.FilePath);
    }

    /// <inheritdoc/>
    protected override TableRow EmptyValue => new(false, JsonRawBytes.Empty);

    /// <inheritdoc/>
    public override TableRow GetRow(long index)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return base.GetRow(index);
    }

    /// <inheritdoc/>
    protected override IEnumerable<TableRow> LoadRows(
        long byteOffset,
        int rowOffsetToSkip,
        int rowsToFetch) =>
        _reader.ReadLines(byteOffset, rowOffsetToSkip, rowsToFetch)
            .Select(static line => new TableRow(JsonLineValidator.IsSingleJsonObject(line.Span), line));

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _reader.Dispose();
        _disposed = true;
    }
}

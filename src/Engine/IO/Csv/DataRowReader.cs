using System.Globalization;
using System.Text;
using nietras.SeparatedValues;

namespace Refedle.Engine.IO.Csv;

/// <summary>
/// Low-level CSV row reader that reads raw CSV data from a file stream.
/// Returns rows as read-only lists of ReadOnlyMemory for memory efficiency.
/// </summary>
public sealed class DataRowReader : IDisposable
{
    private readonly string _filePath;
    private readonly FileStream _fileStream;
    private readonly int _columnCount;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of <see cref="DataRowReader"/>.
    /// </summary>
    /// <param name="filePath">The path to the CSV file.</param>
    /// <param name="columnCount">The number of columns in the CSV file.</param>
    public DataRowReader(string filePath, int columnCount)
    {
        _filePath = filePath;
        _columnCount = columnCount;
        _fileStream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read
        );
    }

    /// <summary>
    /// Reads a specified number of rows from the CSV file starting at the given byte offset.
    /// </summary>
    /// <param name="byteOffset">The byte offset in the file to start reading from.</param>
    /// <param name="rowsToSkip">Number of rows to skip after seeking to the byte offset.</param>
    /// <param name="rowsToRead">Maximum number of rows to read.</param>
    /// <returns>A list of CSV rows. I/O errors yield an empty list.</returns>
    /// <exception cref="InvalidDataException">
    /// A row does not have the header's column count. This covers both the rows in the window and
    /// the rows skipped between the checkpoint and the window.
    /// </exception>
    public IReadOnlyList<CsvDataRow> ReadRows(long byteOffset, int rowsToSkip, int rowsToRead)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (byteOffset < 0 || rowsToRead <= 0)
        {
            return [];
        }

        List<CsvDataRow> rows = [with(rowsToRead)];

        try
        {
            _fileStream.Seek(byteOffset, SeekOrigin.Begin);

            using StreamReader streamReader = new(_fileStream, Encoding.UTF8, leaveOpen: true);
            using SepReader reader = CsvSep.From(streamReader);

            SkipRows(reader, rowsToSkip);
            ReadRowsInto(reader, rowsToRead, rows);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            // Return empty list on I/O errors
            return [];
        }

        return rows;
    }

    /// <summary>
    /// Lazily enumerates the data rows from the start of the file in a single forward pass,
    /// skipping the header. Each enumeration opens its own read-only stream, so it can be
    /// interleaved with <see cref="ReadRows(long, int, int)"/> and other enumerations on the
    /// same reader. A row whose column count differs from the header's makes the enumeration
    /// throw. Unlike <see cref="ReadRows(long, int, int)"/>, I/O errors are not caught and
    /// propagate to the caller.
    /// </summary>
    /// <param name="rowsToSkip">Number of data rows to skip after the header.</param>
    /// <returns>A deferred sequence of CSV rows; the reader must stay undisposed while it is enumerated.</returns>
    /// <exception cref="ObjectDisposedException">
    /// The reader has been disposed, or is disposed during enumeration (thrown on the next advance).
    /// </exception>
    /// <exception cref="InvalidDataException">
    /// Thrown during enumeration when a row's column count differs from the header's.
    /// </exception>
    public IEnumerable<CsvDataRow> EnumerateRows(int rowsToSkip)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return EnumerateRowsCore(rowsToSkip);
    }

    private IEnumerable<CsvDataRow> EnumerateRowsCore(int rowsToSkip)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Open a dedicated stream per enumeration so it never moves the shared stream's position
        using FileStream fileStream = new(_filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using StreamReader streamReader = new(fileStream, Encoding.UTF8);
        using SepReader reader = CsvSep.From(streamReader);

        // Checking disposal before every advance keeps it observable even after the final row,
        // where the underlying reader would otherwise just report the end of input.
        bool advance()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return reader.MoveNext();
        }

        // The header is the reader's first row because CsvSep never treats a row as a header
        if (!advance())
        {
            yield break;
        }

        int skipped = 0;
        while (skipped < rowsToSkip && advance())
        {
            skipped++;
        }

        if (skipped < rowsToSkip)
        {
            yield break;
        }

        while (advance())
        {
            yield return ParseRow(reader.Current);
        }
    }

    // Sep compares each row with the first row it read, which may itself be a skipped row,
    // so a ragged window makes Sep throw. Rethrow with the header's column count in the message.
    private bool MoveNext(SepReader reader)
    {
        try
        {
            return reader.MoveNext();
        }
        catch (InvalidDataException ex)
        {
            throw ColumnCountMismatch(ex);
        }
    }

    private InvalidDataException ColumnCountMismatch(Exception? inner = null) =>
        new(
            string.Create(
                CultureInfo.InvariantCulture,
                $"A row does not have the same number of columns as the header ({_columnCount})."),
            inner);

    // Skipped rows do not go through ParseRow, so they are checked against the header here
    private void SkipRows(SepReader reader, int rowsToSkip)
    {
        int skipped = 0;
        while (skipped < rowsToSkip && MoveNext(reader))
        {
            if (reader.Current.ColCount != _columnCount)
            {
                throw ColumnCountMismatch();
            }

            skipped++;
        }
    }

    private void ReadRowsInto(SepReader reader, int rowsToRead, List<CsvDataRow> rows)
    {
        int readCount = 0;
        while (readCount < rowsToRead && MoveNext(reader))
        {
            SepReader.Row record = reader.Current;
            rows.Add(ParseRow(in record));
            readCount++;
        }
    }

    // Single-pass total length calculation, then a second pass to copy into one shared buffer -
    // avoids one allocation per column.
    private ReadOnlyMemory<char>[] ParseRow(in SepReader.Row record)
    {
        int columnCount = record.ColCount;
        if (columnCount != _columnCount)
        {
            throw ColumnCountMismatch();
        }

        int totalLength = 0;
        for (int i = 0; i < columnCount; i++)
        {
            totalLength += record[i].Span.Length;
        }

        char[] buffer = new char[totalLength];
        ReadOnlyMemory<char>[] columns = new ReadOnlyMemory<char>[columnCount];
        int bufferPos = 0;

        for (int i = 0; i < columnCount; i++)
        {
            ReadOnlySpan<char> colSpan = record[i].Span;
            colSpan.CopyTo(buffer.AsSpan(bufferPos, colSpan.Length));
            columns[i] = new ReadOnlyMemory<char>(buffer, bufferPos, colSpan.Length);
            bufferPos += colSpan.Length;
        }

        return columns;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _fileStream.Dispose();
        _disposed = true;
    }
}

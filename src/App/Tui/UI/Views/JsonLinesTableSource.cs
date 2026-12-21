using System.Text;
using Refedle.Engine.IO.Json;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Models;

namespace Refedle.App.Tui.UI.Views;

/// <summary>
/// Provides virtual table data source for Terminal.Gui's TableView for JSON Lines files.
/// Delegates to RowByteCache for line retrieval and JsonObjectCellExtractor for cell value parsing.
/// </summary>
internal sealed class JsonLinesTableSource : IExtendedTableSource, IDisposable
{
    private readonly RowByteCache _cache;
    private volatile TableSchema _schema;
    private volatile string[] _columnNames;
    private volatile string[] _rawColumnNames;
    private volatile byte[][] _columnNameUtf8;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of <see cref="JsonLinesTableSource"/>.
    /// </summary>
    /// <param name="cache">Row byte cache for line data retrieval.</param>
    /// <param name="schema">Initial schema from first N lines.</param>
    public JsonLinesTableSource(RowByteCache cache, TableSchema schema)
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(schema);
        _cache = cache;
        _schema = schema;
        _columnNames = BuildColumnNames(schema);
        _rawColumnNames = BuildRawColumnNames(schema);
        _columnNameUtf8 = BuildColumnNamesUtf8(schema);
    }

    /// <inheritdoc/>
    public long TotalRows => _cache.TotalRows;

    /// <inheritdoc/>
    public int Columns => _schema.ColumnCount;

    /// <inheritdoc/>
    public string[] ColumnNames => _columnNames;

    /// <inheritdoc/>
    public string[] RawColumnNames => _rawColumnNames;

    /// <inheritdoc/>
    public object this[long row, int col]
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (row < 0 || row >= TotalRows)
            {
                throw new ArgumentOutOfRangeException(nameof(row));
            }

            if (col < 0 || col >= Columns)
            {
                throw new ArgumentOutOfRangeException(nameof(col));
            }

            TableRow tableRow = _cache.GetRow(row);
            if (!tableRow.IsValid)
            {
                return JsonObjectCellExtractor.ErrorValue;
            }

            return JsonObjectCellExtractor.ExtractCell(tableRow.Bytes.Span, _columnNameUtf8[col]).text;
        }
    }

    /// <summary>
    /// Atomically replaces the current schema with a refined version.
    /// Called from the background schema scan when new columns are discovered.
    /// Rebuilds pre-encoded column name arrays before updating the schema reference
    /// so the UI thread always sees a consistent snapshot.
    /// </summary>
    /// <param name="schema">The refined schema to apply.</param>
    public void UpdateSchema(TableSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        string[] newColumnNames = BuildColumnNames(schema);
        string[] newRawColumnNames = BuildRawColumnNames(schema);
        byte[][] newColumnNameUtf8 = BuildColumnNamesUtf8(schema);
        _columnNames = newColumnNames;
        _rawColumnNames = newRawColumnNames;
        _columnNameUtf8 = newColumnNameUtf8;
        _schema = schema;
    }

    private static string[] BuildColumnNames(TableSchema schema) =>
        [.. schema.Columns.Select(static c => $"{c.Name} ({ColumnTypeLabel.ToLabel(c.Type)})")];

    private static string[] BuildRawColumnNames(TableSchema schema) =>
        [.. schema.Columns.Select(static c => c.Name)];

    private static byte[][] BuildColumnNamesUtf8(TableSchema schema) =>
        [.. schema.Columns.Select(static c => Encoding.UTF8.GetBytes(c.Name))];

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _cache.Dispose();
        _disposed = true;
    }
}

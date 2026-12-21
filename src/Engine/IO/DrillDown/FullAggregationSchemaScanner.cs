using System.Diagnostics;
using System.Globalization;
using System.Text;
using Refedle.Engine.IO.JsonArray;
using Refedle.Engine.Models;
using Refedle.Engine.Types;

namespace Refedle.Engine.IO.DrillDown;

/// <summary>
/// Streaming Full Aggregation DrillDown schema scan: traverses a KeyPath for every record via
/// the forward-only RowReader/ElementReader enumerations and folds schema accumulators only —
/// extracted rows are counted and discarded per record, never retained (unlike
/// <see cref="FullAggregationScanner"/>, which materializes every row; ADR-3).
/// </summary>
public static class FullAggregationSchemaScanner
{
    /// <summary>
    /// Scans <paramref name="filePath"/> for all records and traverses <paramref name="keyPath"/>
    /// to fold the union <see cref="TableSchema"/> of every matching leaf row. Returns
    /// <c>Failure</c> when no rows are collected or all collected leaf objects have no keys
    /// (the same conditions <see cref="FullAggregationScanner"/> reports).
    /// </summary>
    /// <remarks>
    /// Full Aggregation applies to JSON Array and JSON Lines input; <see cref="DataFormat.JsonObject"/>
    /// and any other value are unreachable.
    /// </remarks>
    public static Result<TableSchema> Scan(
        string filePath,
        DataFormat format,
        IReadOnlyList<KeyPathSegment> keyPath,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(keyPath);

        return format switch
        {
            DataFormat.JsonArray => ScanJsonArray(filePath, format, keyPath, ct),
            DataFormat.JsonLines => ScanJsonLines(filePath, format, keyPath, ct),
            _ => throw new UnreachableException($"Full aggregation schema scan does not handle format '{format}'."),
        };
    }

    private static Result<TableSchema> ScanJsonArray(
        string filePath,
        DataFormat format,
        IReadOnlyList<KeyPathSegment> keyPath,
        CancellationToken ct)
    {
        using ElementReader elementReader = new(filePath);
        return ScanRecords(elementReader.EnumerateElements(), format, keyPath, ct);
    }

    private static Result<TableSchema> ScanJsonLines(
        string filePath,
        DataFormat format,
        IReadOnlyList<KeyPathSegment> keyPath,
        CancellationToken ct)
    {
        using JsonLines.RowReader rowReader = new(filePath);
        return ScanRecords(InvalidLineFilter.SkipInvalidLines(rowReader.EnumerateLines(0), ct), format, keyPath, ct);
    }

    // The shared accumulation loop: applies KeyPathTraverser per record into scratch rows and
    // keeps only the schema accumulators plus the total row count (needed for nullability
    // accounting).
    private static Result<TableSchema> ScanRecords(
        IEnumerable<JsonRawBytes> records,
        DataFormat format,
        IReadOnlyList<KeyPathSegment> keyPath,
        CancellationToken ct)
    {
        string colName = KeyPathTraverser.LastKeySegment(keyPath);
        byte[] colNameUtf8 = Encoding.UTF8.GetBytes(colName);

        List<FocusedTableRow> scratchRows = [];
        List<string> keyOrder = [];
        HashSet<string> keySet = [with(StringComparer.Ordinal)];
        Dictionary<string, ColumnType> columnTypes = [with(StringComparer.Ordinal)];
        Dictionary<string, int> keyObservedCount = [with(StringComparer.Ordinal)];

        int totalRows = 0;
        long recordNumber = 0L;

        // The token is checked before every MoveNext, including the first, so cancellation is
        // observed even when the input has no records.
        using IEnumerator<JsonRawBytes> enumerator = records.GetEnumerator();
        ct.ThrowIfCancellationRequested();
        while (enumerator.MoveNext())
        {
            scratchRows.Clear();
            recordNumber++;
            KeyPathTraverser.ExtractRows(
                enumerator.Current, keyPath, recordNumber.ToString(CultureInfo.InvariantCulture),
                colName, colNameUtf8, scratchRows, keyOrder, keySet, columnTypes, keyObservedCount);
            totalRows += scratchRows.Count;
            ct.ThrowIfCancellationRequested();
        }

        if (totalRows == 0)
        {
            return Results.Failure<TableSchema>("No matching records found.");
        }

        if (keyOrder.Count == 0)
        {
            return Results.Failure<TableSchema>("All child objects have no keys");
        }

        return Results.Success(SchemaScanner.BuildTableSchema(keyOrder, columnTypes, keyObservedCount, totalRows, format));
    }
}

using Refedle.Engine;
using Refedle.Engine.IO.Csv;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Models;
using Refedle.Engine.Types;
using Refedle.Engine.Utilities;

namespace Refedle.App.Cli.Commands.Apply;

internal static class ColumnNameResolver
{
    public static async Task<Result<IReadOnlyList<string>>> ResolveColumnNamesAsync(
        DataFormat inputFormat,
        string inputFile,
        IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
        CancellationToken ct)
    {
        return inputFormat switch
        {
            DataFormat.Csv => Results.Success(ColumnNameScanner.ScanColumnNames(inputFile)),
            DataFormat.JsonLines => drillDownKeyPath is null
                ? Results.Success<IReadOnlyList<string>>(ResolveJsonLinesColumnNames(inputFile, ct))
                : ResolveFullAggregationColumnNames(inputFile, inputFormat, drillDownKeyPath, ct),
            DataFormat.JsonObject => await ResolveJsonObjectColumnNamesAsync(inputFile, drillDownKeyPath, ct).ConfigureAwait(false),
            DataFormat.JsonArray => drillDownKeyPath is null
                ? throw new InvalidOperationException(
                    "DrillDownRecipeValidator already rejects null drillDownKeyPath for JsonArray input.")
                : ResolveFullAggregationColumnNames(inputFile, inputFormat, drillDownKeyPath, ct),
            _ => throw new NotSupportedException($"Unsupported format: {inputFormat}"),
        };
    }

    // Single DrillDown: resolve the recorded KeyPath to its node, then infer the column set
    // from that node's child objects (the same KeyPathNodeResolver + DrillDownSchemaExtractor
    // pair the TUI replays recipes with).
    private static async Task<Result<IReadOnlyList<string>>> ResolveJsonObjectColumnNamesAsync(
        string inputFile,
        IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
        CancellationToken ct)
    {
        if (drillDownKeyPath is not { Count: > 0 })
        {
            // Same message as the TUI's RecipeCommandHandler.LoadSingleDrillDownRecipe.
            return Results.Failure<IReadOnlyList<string>>(
                "This recipe's DrillDown path is empty, which is not valid for a JSON Object file.");
        }

        byte[] fileBytes = await File.ReadAllBytesAsync(inputFile, ct).ConfigureAwait(false);
        Result<JsonRawBytes> nodeResult = KeyPathNodeResolver.ResolveSingleNode(
            Utf8BomUtility.TrimLeadingUtf8Bom(fileBytes), drillDownKeyPath);
        if (nodeResult.IsFailure)
        {
            return Results.Failure<IReadOnlyList<string>>(nodeResult.Error);
        }

        Result<(TableSchema schema, IReadOnlyList<JsonRawBytes> childRawValues)> extractResult = DrillDownSchemaExtractor.ExtractFromNode(nodeResult.Value, DataFormat.JsonObject);
        if (extractResult.IsFailure)
        {
            return Results.Failure<IReadOnlyList<string>>(extractResult.Error);
        }

        return Results.Success<IReadOnlyList<string>>(
            [.. extractResult.Value.schema.Columns.Select(static c => c.Name)]);
    }

    // Full Aggregation DrillDown (JSON Array and JSON Lines): streams
    // the file through the same batch primitives the record reader uses, folding the schema
    // only — rows are discarded per record. An empty KeyPath is a valid scope (the whole
    // record is the leaf); a null KeyPath is rejected upstream, hence the non-nullable param.
    private static Result<IReadOnlyList<string>> ResolveFullAggregationColumnNames(
        string inputFile,
        DataFormat format,
        IReadOnlyList<KeyPathSegment> drillDownKeyPath,
        CancellationToken ct)
    {
        Result<TableSchema> scanResult = FullAggregationSchemaScanner.Scan(inputFile, format, drillDownKeyPath, ct);
        if (scanResult.IsFailure)
        {
            return Results.Failure<IReadOnlyList<string>>(scanResult.Error);
        }

        return Results.Success<IReadOnlyList<string>>(
            [.. scanResult.Value.Columns.Select(static c => c.Name)]);
    }

    private static List<string> ResolveJsonLinesColumnNames(string inputFile, CancellationToken ct)
    {
        using RowReader rowReader = new(inputFile);

        HashSet<string> seen = [with(StringComparer.Ordinal)];
        List<string> order = [];
        PropertyNameScanner.ScanPropertyNames(
            ThrowIfCancelledBeforeEachLine(rowReader.EnumerateLines(0), ct), seen, order);

        return order;
    }

    // The token is checked before every MoveNext, including the first, so cancellation is
    // observed even when the file has no lines.
    private static IEnumerable<JsonRawBytes> ThrowIfCancelledBeforeEachLine(
        IEnumerable<JsonRawBytes> lines,
        CancellationToken ct)
    {
        using IEnumerator<JsonRawBytes> enumerator = lines.GetEnumerator();
        while (true)
        {
            ct.ThrowIfCancellationRequested();

            if (!enumerator.MoveNext())
            {
                yield break;
            }

            yield return enumerator.Current;
        }
    }
}

using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonArray;
using Refedle.Engine.Types;

namespace Refedle.App.Cli.IO.Factories;

/// <summary>
/// Creates the Full Aggregation DrillDown record reader for JSON Array input: wraps an
/// <see cref="ElementReader"/> in <see cref="JsonArrayBatchSourceReader"/>,
/// and streams through <see cref="FullAggregationRecordReader{TBatchSourceReader}"/> (ADR-3).
/// A null KeyPath throws <see cref="InvalidOperationException"/>: DrillDownRecipeValidator and
/// ColumnNameResolver have already validated the same input before dispatch, so reaching this
/// factory with one is an upstream-contract violation. The Runner's catch-all reports the
/// message with exit code 1.
/// </summary>
[RecordReader(DataFormat.JsonArray)]
internal readonly struct JsonArrayRecordReaderFactory
    : IRecordReaderFactory<FullAggregationRecordReader<JsonArrayBatchSourceReader>>
{
    public ValueTask<FullAggregationRecordReader<JsonArrayBatchSourceReader>> CreateAsync(
        string inputFile,
        IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
        IReadOnlyList<string> inputColumnNames,
        BatchOutputSchema outputSchema,
        IAppLogger logger,
        IssueCollector collector,
        CancellationToken ct)
    {
        if (drillDownKeyPath is null)
        {
            throw new InvalidOperationException(
                "DrillDownRecipeValidator and ColumnNameResolver already validated drillDownKeyPath for JsonArray input.");
        }

        // A zero-element array ("[]") still memory-maps, so ElementReader is always constructible.
        ElementReader elementReader = new(inputFile);
        return new(new FullAggregationRecordReader<JsonArrayBatchSourceReader>(
            new JsonArrayBatchSourceReader(elementReader), drillDownKeyPath, inputColumnNames, outputSchema));
    }
}

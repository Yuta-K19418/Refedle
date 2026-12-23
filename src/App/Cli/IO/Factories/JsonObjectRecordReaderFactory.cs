using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Models;
using Refedle.Engine.Types;
using Refedle.Engine.Utilities;

namespace Refedle.App.Cli.IO.Factories;

/// <summary>
/// Creates the Single DrillDown record reader for JSON Object input. All failure modes
/// throw <see cref="InvalidOperationException"/>: DrillDownRecipeValidator and
/// ColumnNameResolver have already validated and resolved the same input before dispatch,
/// so reaching this factory with a null/empty KeyPath or an unresolvable path is an
/// upstream-contract violation. The Runner's catch-all reports the message with exit code 1.
/// </summary>
[RecordReader(DataFormat.JsonObject)]
internal readonly struct JsonObjectRecordReaderFactory : IRecordReaderFactory<JsonObjectRecordReader>
{
    public async ValueTask<JsonObjectRecordReader> CreateAsync(
        string inputFile,
        IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
        IReadOnlyList<string> inputColumnNames,
        BatchOutputSchema outputSchema,
        IAppLogger logger,
        IssueCollector collector,
        CancellationToken ct)
    {
        if (drillDownKeyPath is not { Count: > 0 })
        {
            throw new InvalidOperationException(
                "DrillDownRecipeValidator and ColumnNameResolver already validated drillDownKeyPath for JsonObject input.");
        }

        byte[] fileBytes = await File.ReadAllBytesAsync(inputFile, ct).ConfigureAwait(false);
        Result<JsonRawBytes> nodeResult = KeyPathNodeResolver.ResolveSingleNode(
            Utf8BomUtility.TrimLeadingUtf8Bom(fileBytes), drillDownKeyPath);
        if (nodeResult.IsFailure)
        {
            throw new InvalidOperationException(nodeResult.Error);
        }

        Result<(TableSchema schema, IReadOnlyList<JsonRawBytes> childRawValues)> extractResult = DrillDownSchemaExtractor.ExtractFromNode(nodeResult.Value, DataFormat.JsonObject);
        if (extractResult.IsFailure)
        {
            throw new InvalidOperationException(extractResult.Error);
        }

        return new JsonObjectRecordReader(extractResult.Value.childRawValues, inputColumnNames, outputSchema);
    }
}

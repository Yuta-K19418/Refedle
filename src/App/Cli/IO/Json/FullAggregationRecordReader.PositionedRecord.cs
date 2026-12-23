using System.Globalization;
using Refedle.Engine.IO.DrillDown;

namespace Refedle.App.Cli.IO.Json;

// Suppressed per line: a GlobalSuppressions entry for the type would also hide its other MA0240 diagnostics.
#pragma warning disable MA0240
internal partial struct FullAggregationRecordReader<TBatchSourceReader>
#pragma warning restore MA0240
{
    private readonly record struct PositionedRecord(int RowPosition, int ItemNumber, JsonRawBytes Bytes)
    {
        public PositionedRecord Next(FocusedTableRow record)
        {
            int rowPosition = ParseRowPosition(record.HashValue);
            return new(rowPosition, IncrementOrResetItemNumber(rowPosition), record.Bytes);
        }

        // The records of one row are contiguous and one row never spans batches,
        // so items are counted here.
        private int IncrementOrResetItemNumber(int rowPosition) =>
            rowPosition == RowPosition ? ItemNumber + 1 : 1;

        // A position hash starts with its row's 1-based position within the batch.
        private static int ParseRowPosition(ReadOnlySpan<char> hash)
        {
            int separator = hash.IndexOf(':');
            return int.Parse(separator < 0 ? hash : hash[..separator], CultureInfo.InvariantCulture);
        }
    }
}

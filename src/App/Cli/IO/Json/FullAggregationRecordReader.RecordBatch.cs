using Refedle.Engine.IO.DrillDown;

namespace Refedle.App.Cli.IO.Json;

// Suppressed per line: a GlobalSuppressions entry for the type would also hide its other MA0240 diagnostics.
#pragma warning disable MA0240
internal partial struct FullAggregationRecordReader<TBatchSourceReader>
#pragma warning restore MA0240
{
    private record struct RecordBatch(
        IReadOnlyList<FocusedTableRow> Records, IReadOnlyList<long> RowNumbers)
    {
        private int _index = -1;

        public PositionedRecord Current { get; private set; }

        public readonly long RowNumber => RowNumbers[Current.RowPosition - 1];

        public bool MoveNext()
        {
            _index++;
            if (_index >= Records.Count)
            {
                return false;
            }

            Current = Current.Next(Records[_index]);
            return true;
        }
    }
}

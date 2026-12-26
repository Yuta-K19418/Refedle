using Refedle.App.Cli.IO;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO;

namespace Refedle.Tests.App.Cli.Commands.Apply;

public sealed partial class RecordProcessorTests
{
    private struct TestRecordReader : IRecordReader
    {
        public string[][] Records;
        public IReadOnlyList<FilterSpec> Filters;
        public CancellationTokenSource? CancellationTokenSource;
        public int CancelAfter;
        public CellPresence[][]? Presences;
        public Action<int>? MoveNextCallback;
        private int _currentIndex;
        private int _recordsProcessed;

        public TestRecordReader(
            string[][] records,
            IReadOnlyList<FilterSpec> filters,
            CancellationTokenSource? cancellationTokenSource = null,
            int cancelAfter = -1,
            CellPresence[][]? presences = null,
            Action<int>? moveNextCallback = null)
        {
            Records = records;
            Filters = filters;
            CancellationTokenSource = cancellationTokenSource;
            CancelAfter = cancelAfter;
            Presences = presences;
            MoveNextCallback = moveNextCallback;
            _currentIndex = -1;
            _recordsProcessed = 0;
        }

        public readonly void Dispose() { }

        public ValueTask<bool> MoveNextAsync(CancellationToken ct)
        {
            _recordsProcessed++;

            if (CancelAfter >= 0 && _recordsProcessed > CancelAfter && CancellationTokenSource != null)
            {
                CancellationTokenSource.Cancel();
            }

            _currentIndex++;
            MoveNextCallback?.Invoke(_currentIndex);

            bool hasNext = _currentIndex < Records.Length;

            return ValueTask.FromResult(hasNext);
        }

        public readonly string CurrentId => $"Row {_currentIndex + 1}";

        public readonly bool EvaluateFilters()
        {
            if (Filters.Count == 0)
            {
                return true;
            }

            string[] currentRecord = Records[_currentIndex];

            foreach (FilterSpec filter in Filters)
            {
                if (filter.SourceColumnIndex >= currentRecord.Length)
                {
                    return false;
                }

                ReadOnlySpan<char> valueSpan = currentRecord[filter.SourceColumnIndex].AsSpan();

                if (!FilterEvaluator.EvaluateFilter(valueSpan, filter))
                {
                    return false;
                }
            }

            return true;
        }

        public readonly CellData GetCellData(int outputColumnIndex)
        {
            CellPresence presence = Presences is null ? CellPresence.Value : Presences[_currentIndex][outputColumnIndex];
            return new CellData(Records[_currentIndex][outputColumnIndex], presence);
        }
    }
}

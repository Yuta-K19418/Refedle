using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Models.Actions;

namespace Refedle.Tests.App.Tui.UI.Views;

public sealed class FocusedTableFilterRowIndexerTests
{
    /// <summary>
    /// Builds rows whose JSON properties are named after <see cref="ColumnNames"/>; column 0 of
    /// <paramref name="data"/> is the row's hash value, the remaining columns are the cells.
    /// </summary>
    private static FocusedTableRow[] Rows(string[][] data) =>
        [.. data.Select(static r => new FocusedTableRow(
            Encoding.UTF8.GetBytes(
                "{" + string.Join(",", r.Skip(1).Select(static (v, i) => $"\"c{i}\":{JsonSerializer.Serialize(v)}")) + "}"),
            r[0]))];

    private static FocusedTableRow[] RawRows(params string[] jsonLines) =>
        [.. jsonLines.Select(static (l, i) => new FocusedTableRow(Encoding.UTF8.GetBytes(l), $"[{i}]"))];

    /// <summary>Column names matching the properties <see cref="Rows"/> writes.</summary>
    private static readonly byte[][] ColumnNames = [.. Enumerable.Range(0, 3).Select(static i => Encoding.UTF8.GetBytes($"c{i}"))];

    /// <summary>
    /// Rows whose read of a configured row blocks until released, so tests can cancel
    /// the scan while a batch is in flight without sleeping.
    /// </summary>
    private sealed class GatedFocusedRows(string[][] data, int gateRowIndex) : IReadOnlyList<FocusedTableRow>, IDisposable
    {
        private readonly FocusedTableRow[] _rows = Rows(data);
        private readonly ManualResetEventSlim _gate = new(false);
        private long _readCount;

        public TaskCompletionSource GateReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Count => _rows.Length;
        public long ReadCount => Interlocked.Read(ref _readCount);

        public FocusedTableRow this[int index]
        {
            get
            {
                Interlocked.Increment(ref _readCount);
                if (index == gateRowIndex)
                {
                    GateReached.TrySetResult();
                    _gate.Wait();
                }

                return _rows[index];
            }
        }

        public IEnumerator<FocusedTableRow> GetEnumerator() => ((IEnumerable<FocusedTableRow>)_rows).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

        public void ReleaseGate() => _gate.Set();

        public void Dispose() => _gate.Dispose();
    }

    private static FilterSpec MakeSpec(int sourceColumnIndex, string value) =>
        new(sourceColumnIndex, ComparisonType.Text, FilterOperator.Equals, value);

    /// <summary>
    /// Joins a gated scan's worker with a bounded wait: WhenAny observes a canceled or
    /// faulted worker without throwing, while a worker stuck past the bound fails the test.
    /// </summary>
    private static async Task JoinScanWorkerAsync(Task build)
    {
        await Task.WhenAny(build.WaitAsync(TimeSpan.FromSeconds(30)));
        build.IsCompleted.Should().BeTrue("a scan worker must terminate within the bounded cleanup wait");
    }

    /// <summary>
    /// Rows whose read of a configured row throws, so tests can fault the scan at a
    /// chosen row deterministically.
    /// </summary>
    private sealed class FaultingFocusedRows(string[][] data, int faultRowIndex) : IReadOnlyList<FocusedTableRow>
    {
        private readonly FocusedTableRow[] _rows = Rows(data);

        public int Count => _rows.Length;

        public FocusedTableRow this[int index] =>
            index == faultRowIndex ? throw new InvalidOperationException("row read failed") : _rows[index];

        public IEnumerator<FocusedTableRow> GetEnumerator() => ((IEnumerable<FocusedTableRow>)_rows).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>Threshold used by tests that do not target the threshold wait itself.</summary>
    private const int RevealThreshold = 200;

    [Fact]
    public void Constructor_WithNullSource_ThrowsArgumentNullException()
    {
        // Arrange

        // Act
        Func<FocusedTableFilterRowIndexer> act = () => new FocusedTableFilterRowIndexer(rows: null!, ColumnNames, [], RevealThreshold);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Constructor_WithNullColumnNames_ThrowsArgumentNullException()
    {
        // Arrange

        // Act
        Func<FocusedTableFilterRowIndexer> act = () => new FocusedTableFilterRowIndexer(Rows([]), columnNamesUtf8: null!, [], RevealThreshold);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Constructor_WithNullFilterSpecs_ThrowsArgumentNullException()
    {
        // Arrange

        // Act
        Func<FocusedTableFilterRowIndexer> act = () => new FocusedTableFilterRowIndexer(Rows([]), ColumnNames, filterSpecs: null!, RevealThreshold);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void Constructor_WithNonPositiveRevealThreshold_ThrowsArgumentOutOfRangeException(int revealThreshold)
    {
        // Arrange

        // Act
        Func<FocusedTableFilterRowIndexer> act = () => new FocusedTableFilterRowIndexer(Rows([]), ColumnNames, [], revealThreshold);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task BuildIndexAsync_MatchesOnlyRowsSatisfyingFilter()
    {
        // Arrange
        FocusedTableRow[] source = Rows([["[0]", "A"], ["[1]", "B"], ["[2]", "A"]]);
        FocusedTableFilterRowIndexer indexer = new(source, ColumnNames, [MakeSpec(0, "A")], RevealThreshold);

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        indexer.TotalMatchedRows.Should().Be(2);
        indexer.GetSourceRow(0).Should().Be(0);
        indexer.GetSourceRow(1).Should().Be(2);
    }

    [Fact]
    public async Task BuildIndexAsync_WithMultipleSpecs_UsesAndSemantics()
    {
        // Arrange
        FocusedTableRow[] source = Rows([["[0]", "A", "x"], ["[1]", "A", "y"], ["[2]", "B", "y"]]);
        FocusedTableFilterRowIndexer indexer = new(source, ColumnNames, [MakeSpec(0, "A"), MakeSpec(1, "y")], RevealThreshold);

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        indexer.TotalMatchedRows.Should().Be(1);
        indexer.GetSourceRow(0).Should().Be(1);
    }

    [Theory]
    [InlineData(FilterOperator.NotEquals, "a", 2)]
    [InlineData(FilterOperator.NotContains, "a", 2)]
    [InlineData(FilterOperator.Equals, "<null>", 1)]
    [InlineData(FilterOperator.Equals, "<error>", 1)]
    [InlineData(FilterOperator.Contains, "null", 1)]
    [InlineData(FilterOperator.StartsWith, "<", 2)]
    [InlineData(FilterOperator.EndsWith, ">", 2)]
    public async Task BuildIndexAsync_LiteralNullOrErrorStringCell_IsEvaluatedAsRealValue(
        FilterOperator op, string filterValue, int expectedMatches)
    {
        // Arrange — the strings "<null>" and "<error>" are ordinary values, not placeholders
        FilterSpec spec = new(0, ComparisonType.Text, op, filterValue);
        FocusedTableRow[] rows = Rows([["[0]", "<null>"], ["[1]", "<error>"]]);
        FocusedTableFilterRowIndexer indexer = new(rows, ColumnNames, [spec], RevealThreshold);

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        indexer.TotalMatchedRows.Should().Be(expectedMatches);
    }

    [Theory]
    [InlineData(FilterOperator.NotEquals, "a")]
    [InlineData(FilterOperator.NotContains, "a")]
    [InlineData(FilterOperator.Equals, "<null>")]
    [InlineData(FilterOperator.Contains, "null")]
    [InlineData(FilterOperator.StartsWith, "<")]
    [InlineData(FilterOperator.EndsWith, ">")]
    [InlineData(FilterOperator.Equals, "<error>")]
    public async Task BuildIndexAsync_NullMissingOrInvalidCell_IsExcludedForEveryStringOperator(
        FilterOperator op, string filterValue)
    {
        // Arrange — JSON null, an absent property and an unreadable row are excluded
        // before evaluation, even for operators whose text would match
        FilterSpec spec = new(0, ComparisonType.Text, op, filterValue);
        FocusedTableRow[] rows = RawRows("""{"c0":null}""", """{"other":1}""", "[1,2]");
        FocusedTableFilterRowIndexer indexer = new(rows, ColumnNames, [spec], RevealThreshold);

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        indexer.TotalMatchedRows.Should().Be(0);
    }

    [Fact]
    public async Task BuildIndexAsync_ExcludedRowsBetweenValidRows_KeepsSourceRowIndices()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.NotEquals, "a");
        FocusedTableRow[] rows = RawRows(
            """{"c0":"b"}""",
            """{"c0":"<null>"}""",
            """{"c0":null}""",
            """{"c0":"<error>"}""",
            """{"other":1}""",
            """{"c0":""}""");
        FocusedTableFilterRowIndexer indexer = new(rows, ColumnNames, [spec], RevealThreshold);

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert — literal strings and the empty string are evaluated; null and absent are not
        indexer.TotalMatchedRows.Should().Be(4);
        indexer.GetSourceRow(0).Should().Be(0);
        indexer.GetSourceRow(1).Should().Be(1);
        indexer.GetSourceRow(2).Should().Be(3);
        indexer.GetSourceRow(3).Should().Be(5);
    }

    [Theory]
    [InlineData("x", 1, 0)]
    [InlineData("", 0, -1)]
    public async Task BuildIndexAsync_EmptyColumnName_MatchesOnlyRowsHoldingAValue(
        string filterValue, int expectedMatches, int expectedFirstRow)
    {
        // Arrange — "" is a valid JSON property name; null and an absent property are excluded
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.Equals, filterValue);
        FocusedTableRow[] rows = RawRows("""{"":"x"}""", """{"":null}""", """{"other":1}""");
        FocusedTableFilterRowIndexer indexer = new(rows, [[]], [spec], RevealThreshold);

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        indexer.TotalMatchedRows.Should().Be(expectedMatches);
        indexer.GetSourceRow(0).Should().Be(expectedFirstRow);
    }

    [Fact]
    public async Task BuildIndexAsync_EmptyColumnNameHoldingEmptyString_MatchesEqualsEmpty()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.Equals, "");
        FocusedTableRow[] rows = RawRows("""{"":""}""", """{"":"x"}""");
        FocusedTableFilterRowIndexer indexer = new(rows, [[]], [spec], RevealThreshold);

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        indexer.TotalMatchedRows.Should().Be(1);
        indexer.GetSourceRow(0).Should().Be(0);
    }

    [Fact]
    public async Task BuildIndexAsync_SpecColumnBeyondColumnNames_Faults()
    {
        // Arrange — as when the table source was indexed directly, an out-of-range column is not tolerated
        FilterSpec spec = new(5, ComparisonType.Text, FilterOperator.Equals, "");
        FocusedTableRow[] rows = Rows([["[0]", "A"]]);
        FocusedTableFilterRowIndexer indexer = new(rows, ColumnNames, [spec], RevealThreshold);

        // Act
        Func<Task> act = () => indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<Exception>();
    }

    [Fact]
    public async Task BuildIndexAsync_WithMoreRowsThanOneBatch_ScansAllRows()
    {
        // Arrange
        string[] labels = ["A", "B"];
        string[][] rows = [.. Enumerable.Range(0, 2500).Select(i => new[] { $"[{i}]", labels[i % 2] })];
        FocusedTableFilterRowIndexer indexer = new(Rows(rows), ColumnNames, [MakeSpec(0, "A")], RevealThreshold);

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        indexer.TotalMatchedRows.Should().Be(1250);
        indexer.GetSourceRow(1249).Should().Be(2498);
    }

    [Fact]
    public async Task BuildIndexAsync_WhenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        FocusedTableFilterRowIndexer indexer = new(Rows([["[0]", "A"]]), ColumnNames, [MakeSpec(0, "A")], RevealThreshold);
        using CancellationTokenSource cts = new();
        await cts.CancelAsync();

        // Act
        Func<Task> act = () => indexer.BuildIndexAsync(cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        indexer.TotalMatchedRows.Should().Be(0);
    }

    [Fact]
    public async Task BuildIndexAsync_WithSingleBatch_FiresProgressChangedOnceWithFinalCounts()
    {
        // Arrange
        FocusedTableRow[] source = Rows([["[0]", "A"], ["[1]", "B"]]);
        FocusedTableFilterRowIndexer indexer = new(source, ColumnNames, [MakeSpec(0, "A")], RevealThreshold);
        List<(int scannedRows, int totalRows)> events = [];
        indexer.ProgressChanged += (scannedRows, totalRows) => events.Add((scannedRows, totalRows));

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        events.Should().ContainSingle().Which.Should().Be((2, 2));
    }

    [Fact]
    public async Task BuildIndexAsync_WithMultipleBatches_ProgressReportsEveryBatchBoundary()
    {
        // Arrange
        string[][] rows = [.. Enumerable.Range(0, 2500).Select(i => new[] { $"[{i}]", "A" })];
        FocusedTableFilterRowIndexer indexer = new(Rows(rows), ColumnNames, [MakeSpec(0, "A")], RevealThreshold);
        List<(int scannedRows, int totalRows)> events = [];
        indexer.ProgressChanged += (scannedRows, totalRows) => events.Add((scannedRows, totalRows));

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert — each batch advances the scan by more than 1% of the total, so all of them notify
        events.Should().Equal((1000, 2500), (2000, 2500), (2500, 2500));
    }

    [Fact]
    public async Task BuildIndexAsync_WithManyRows_SkipsBatchesBelowOnePercentAndReportsShortFinalBatch()
    {
        // Arrange — each 1000-row batch is below 1% of 150001 rows, so some batches are skipped
        string[][] rows = [.. Enumerable.Range(0, 150_001).Select(i => new[] { $"[{i}]", "A" })];
        FocusedTableFilterRowIndexer indexer = new(Rows(rows), ColumnNames, [MakeSpec(0, "A")], RevealThreshold);
        List<(int scannedRows, int totalRows)> events = [];
        indexer.ProgressChanged += (scannedRows, totalRows) => events.Add((scannedRows, totalRows));

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        events.Should().NotContain((1_000, 150_001));
        events.Should().Contain((2_000, 150_001));
        events.Should().NotContain((3_000, 150_001));
        events.Should().Contain((4_000, 150_001));
        events[^2].Should().Be((150_000, 150_001));
        events[^1].Should().Be((150_001, 150_001));
    }

    [Fact]
    public async Task BuildIndexAsync_WithEmptySource_CompletesWithoutProgress()
    {
        // Arrange
        FocusedTableFilterRowIndexer indexer = new(Rows([]), ColumnNames, [MakeSpec(0, "A")], RevealThreshold);
        List<(int scannedRows, int totalRows)> events = [];
        indexer.ProgressChanged += (scannedRows, totalRows) => events.Add((scannedRows, totalRows));

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        indexer.TotalMatchedRows.Should().Be(0);
        events.Should().BeEmpty();
    }

    [Fact]
    public async Task BuildIndexAsync_WithEmptySourceAndCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        FocusedTableFilterRowIndexer indexer = new(Rows([]), ColumnNames, [MakeSpec(0, "A")], RevealThreshold);
        using CancellationTokenSource cts = new();
        await cts.CancelAsync();

        // Act
        Func<Task> act = () => indexer.BuildIndexAsync(cts.Token);

        // Assert — the final token check covers the empty source, where the loop never runs
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task BuildIndexAsync_CancelledDuringFinalBatch_ThrowsWithoutFinalProgressNotification()
    {
        // Arrange — 2000 rows = 2 batches; the gate blocks on the final row of the final batch
        string[][] rows = [.. Enumerable.Range(0, 2000).Select(i => new[] { $"[{i}]", "A" })];
        using GatedFocusedRows source = new(rows, gateRowIndex: 1999);
        FocusedTableFilterRowIndexer indexer = new(source, ColumnNames, [MakeSpec(0, "A")], RevealThreshold);
        List<(int scannedRows, int totalRows)> events = [];
        indexer.ProgressChanged += (scannedRows, totalRows) => events.Add((scannedRows, totalRows));
        using CancellationTokenSource cts = new();

        // Act
        Task build = Task.Run(() => indexer.BuildIndexAsync(cts.Token));
        try
        {
            await source.GateReached.Task;
            await cts.CancelAsync();
            source.ReleaseGate();

            // Assert — the in-flight batch finishes, then the post-yield token check throws
            // before the final progress notification fires
            Func<Task> assertBuild = () => build;
            await assertBuild.Should().ThrowAsync<OperationCanceledException>();
            events.Should().ContainSingle().Which.Should().Be((1000, 2000));
            indexer.TotalMatchedRows.Should().Be(2000);
        }
        finally
        {
            // every exit releases the gate, cancels, and joins the worker before the
            // gate event and shared test state are disposed
            source.ReleaseGate();
            await cts.CancelAsync();
            await JoinScanWorkerAsync(build);
        }
    }

    [Fact]
    public async Task BuildIndexAsync_CancelledMidScan_StopsReadingSourceAfterInFlightBatch()
    {
        // Arrange — 3000 rows = 3 batches; the gate blocks on the last row of batch 2
        string[][] rows = [.. Enumerable.Range(0, 3000).Select(i => new[] { $"[{i}]", "A" })];
        using GatedFocusedRows source = new(rows, gateRowIndex: 1999);
        FocusedTableFilterRowIndexer indexer = new(source, ColumnNames, [MakeSpec(0, "A")], RevealThreshold);
        using CancellationTokenSource cts = new();

        // Act
        Task build = Task.Run(() => indexer.BuildIndexAsync(cts.Token));
        try
        {
            await source.GateReached.Task;
            await cts.CancelAsync();
            source.ReleaseGate();

            // Assert — one read per row: batch 3 is never read after cancellation
            Func<Task> assertBuild = () => build;
            await assertBuild.Should().ThrowAsync<OperationCanceledException>();
            source.ReadCount.Should().Be(2000);
            indexer.TotalMatchedRows.Should().Be(2000);
        }
        finally
        {
            source.ReleaseGate();
            await cts.CancelAsync();
            await JoinScanWorkerAsync(build);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void GetSourceRow_BeforeBuildOrOutOfRange_ReturnsMinusOne(int filteredRow)
    {
        // Arrange
        FocusedTableFilterRowIndexer indexer = new(Rows([["[0]", "A"]]), ColumnNames, [MakeSpec(0, "A")], RevealThreshold);

        // Act
        int sourceRow = indexer.GetSourceRow(filteredRow);

        // Assert
        sourceRow.Should().Be(-1);
    }

    [Fact]
    public async Task BuildIndexAsync_WhenMatchesReachThreshold_CompletesThresholdReachedMidScan()
    {
        // Arrange — threshold 2 of 3 matches; the gate blocks on the final row, after the threshold
        string[][] rows = [.. Enumerable.Range(0, 3).Select(static i => new[] { $"[{i}]", "A" })];
        using GatedFocusedRows source = new(rows, gateRowIndex: 2);
        FocusedTableFilterRowIndexer indexer = new(source, ColumnNames, [MakeSpec(0, "A")], 2);

        // Act
        Task build = Task.Run(() => indexer.BuildIndexAsync(CancellationToken.None));
        try
        {
            await indexer.ThresholdReached.WaitAsync(TimeSpan.FromSeconds(30));

            // Assert — the threshold completes while the scan is provably still running
            build.IsCompleted.Should().BeFalse();
            source.ReleaseGate();
            await build;
            indexer.ThresholdReached.Status.Should().Be(TaskStatus.RanToCompletion);
        }
        finally
        {
            source.ReleaseGate();
            await JoinScanWorkerAsync(build);
        }
    }

    [Fact]
    public async Task BuildIndexAsync_WithFewerMatchesThanThreshold_CancelsThresholdReachedOnCompletion()
    {
        // Arrange — a single match never reaches the threshold of 2
        FocusedTableFilterRowIndexer indexer = new(
            Rows([["[0]", "A"], ["[1]", "B"]]), ColumnNames, [MakeSpec(0, "A")], 2);

        // Act
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert — a successful sub-threshold scan cancels the wait instead of leaving it pending
        indexer.ThresholdReached.Status.Should().Be(TaskStatus.Canceled);
        indexer.TotalMatchedRows.Should().Be(1);
    }

    [Fact]
    public async Task BuildIndexAsync_WhenCancelledBelowThreshold_CancelsThresholdReached()
    {
        // Arrange — one match against threshold 2; the gate blocks before the batch can finish
        string[][] rows =
        [
            ["[0]", "A"],
            ["[1]", "B"],
        ];
        using GatedFocusedRows source = new(rows, gateRowIndex: 1);
        FocusedTableFilterRowIndexer indexer = new(source, ColumnNames, [MakeSpec(0, "A")], 2);
        using CancellationTokenSource cts = new();

        // Act
        Task build = Task.Run(() => indexer.BuildIndexAsync(cts.Token));
        try
        {
            await source.GateReached.Task;
            await cts.CancelAsync();
            source.ReleaseGate();

            // Assert — the canceled scan cancels the pending threshold wait as well
            Func<Task> assertBuild = () => build;
            await assertBuild.Should().ThrowAsync<OperationCanceledException>();
            indexer.ThresholdReached.Status.Should().Be(TaskStatus.Canceled);
        }
        finally
        {
            source.ReleaseGate();
            await cts.CancelAsync();
            await JoinScanWorkerAsync(build);
        }
    }

    [Fact]
    public async Task BuildIndexAsync_WhenCancelledAfterThresholdReached_KeepsThresholdCompleted()
    {
        // Arrange — threshold 1 fires at the first match; the gate blocks on the next row
        string[][] rows =
        [
            ["[0]", "A"],
            ["[1]", "A"],
        ];
        using GatedFocusedRows source = new(rows, gateRowIndex: 1);
        FocusedTableFilterRowIndexer indexer = new(source, ColumnNames, [MakeSpec(0, "A")], 1);
        using CancellationTokenSource cts = new();

        // Act
        Task build = Task.Run(() => indexer.BuildIndexAsync(cts.Token));
        try
        {
            await indexer.ThresholdReached.WaitAsync(TimeSpan.FromSeconds(30));
            await source.GateReached.Task;
            await cts.CancelAsync();
            source.ReleaseGate();

            // Assert — the late cancel cannot undo an already completed threshold wait
            Func<Task> assertBuild = () => build;
            await assertBuild.Should().ThrowAsync<OperationCanceledException>();
            indexer.ThresholdReached.Status.Should().Be(TaskStatus.RanToCompletion);
        }
        finally
        {
            source.ReleaseGate();
            await cts.CancelAsync();
            await JoinScanWorkerAsync(build);
        }
    }

    [Fact]
    public async Task BuildIndexAsync_WhenSourceFaultsBeforeThreshold_ThrowsAndCancelsThresholdReached()
    {
        // Arrange — one match stays below threshold 2; the second row's read faults
        FocusedTableFilterRowIndexer indexer = new(
            new FaultingFocusedRows([["[0]", "A"], ["[1]", "A"]], faultRowIndex: 1), ColumnNames, [MakeSpec(0, "A")], 2);

        // Act
        Func<Task> act = () => indexer.BuildIndexAsync(CancellationToken.None);

        // Assert — the fault propagates and the finally block cancels the pending threshold wait
        await act.Should().ThrowAsync<InvalidOperationException>();
        indexer.ThresholdReached.Status.Should().Be(TaskStatus.Canceled);
    }

    [Fact]
    public async Task BuildIndexAsync_WhenSourceFaultsAfterThresholdReached_ThrowsAndKeepsThresholdCompleted()
    {
        // Arrange — threshold 1 fires at the first match; the second row's read faults
        FocusedTableFilterRowIndexer indexer = new(
            new FaultingFocusedRows([["[0]", "A"], ["[1]", "A"]], faultRowIndex: 1), ColumnNames, [MakeSpec(0, "A")], 1);

        // Act
        Func<Task> act = () => indexer.BuildIndexAsync(CancellationToken.None);

        // Assert — the fault cannot undo an already completed threshold wait
        await act.Should().ThrowAsync<InvalidOperationException>();
        indexer.ThresholdReached.Status.Should().Be(TaskStatus.RanToCompletion);
    }
}

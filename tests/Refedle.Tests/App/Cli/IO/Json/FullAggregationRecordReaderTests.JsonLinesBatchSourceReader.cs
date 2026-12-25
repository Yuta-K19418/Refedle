using AwesomeAssertions;
using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Models.Actions;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed partial class FullAggregationRecordReaderTests
{
    [Fact]
    public async Task JsonLines_MoveNextAsync_IteratesEveryRecordAcrossBatchBoundaryThenStops()
    {
        // Arrange — 1501 lines exceed BatchSize (1000), forcing a second ReadBatch.
        string[] lines = [.. Enumerable.Range(0, 1501).Select(i => $$"""{"id":{{i}}}""")];
        using IRecordReader reader = BuildJsonLinesReader(lines, KeyPath(), ["id"]);

        // Act
        (int count, string? lastId) = await DrainColumn0Async(reader);

        // Assert
        count.Should().Be(1501);
        lastId.Should().Be("1500");
    }

    [Fact]
    public async Task JsonLines_MoveNextAsync_DrillDownAcrossBatchBoundaries_ReturnsEveryRecordOnceInOrder()
    {
        // Arrange — 2,500 rows span three batches (1000 + 1000 + 500); each expands to two records.
        const int rowCount = 2_500;
        string[] lines = [.. Enumerable.Range(0, rowCount).Select(DrillDownRow)];
        using IRecordReader reader = BuildJsonLinesReader(lines, KeyPath("orders"), ["orderId", "item"]);

        // Act
        List<string> records = await DrainColumnsAsync(reader, 2);

        // Assert
        records.Should().Equal(ExpectedDrillDownRecords(rowCount));
    }

    [Fact]
    public async Task JsonLines_MoveNextAsync_AfterExhaustion_KeepsReturningFalse()
    {
        // Arrange — a single child record: the first call consumes it and every later call returns false.
        using FullAggregationRecordReader<JsonLinesBatchSourceReader> reader = BuildJsonLinesReader(
            ["""{"orders":[{"id":1}]}"""], KeyPath("orders"), ["id"]);

        // Act
        bool[] results =
        [
            await reader.MoveNextAsync(default),
            await reader.MoveNextAsync(default),
            await reader.MoveNextAsync(default),
        ];

        // Assert
        results.Should().Equal([true, false, false]);
    }

    [Fact]
    public async Task JsonLines_MoveNextAsync_FirstBatchYieldsNoRecords_ContinuesToLaterBatches()
    {
        // Arrange — the first 1000 lines have no "orders" key, so the reader must not stop at the empty batch.
        string[] lines =
        [
            .. Enumerable.Range(0, 1000).Select(i => $$"""{"other":{{i}}}"""),
            """{"orders":[{"id":1},{"id":2}]}""",
        ];
        using IRecordReader reader = BuildJsonLinesReader(lines, KeyPath("orders"), ["id"]);

        // Act
        List<string> records = await DrainColumnsAsync(reader, 1);

        // Assert
        records.Should().Equal(["1", "2"]);
    }

    [Theory]
    [InlineData("{\"orders\":[{\"id\":1}]}\n\n{\"orders\":[{\"id\":2}]}")]
    [InlineData("{\"orders\":[{\"id\":1}]}\n   \n{\"orders\":[{\"id\":2}]}")]
    [InlineData("{\"orders\":[{\"id\":1}]}\n\t\n{\"orders\":[{\"id\":2}]}")]
    [InlineData("{\"orders\":[{\"id\":1}]}\n{\"orders\":[{\"id\":2}]}\n\n")]
    public async Task ReadAsync_JsonLinesWithBlankLines_YieldsRecordsFromNonBlankLines(string content)
    {
        // Arrange
        using IRecordReader reader = BuildJsonLinesReader([content], KeyPath("orders"), ["id"]);

        // Act
        List<string> records = await DrainColumnsAsync(reader, 1);

        // Assert
        records.Should().Equal(["1", "2"]);
    }

    [Fact]
    public async Task JsonLines_GetCellData_DelegatesToTypedCellReaderByOutputColumn()
    {
        // Arrange
        using FullAggregationRecordReader<JsonLinesBatchSourceReader> reader = BuildJsonLinesReader(
            ["""{"orders":[{"id":42,"item":"widget"}]}"""], KeyPath("orders"), ["id", "item"]);

        // Act
        await reader.MoveNextAsync(default);
        string id = reader.GetCellData(0).Value.ToString();
        string item = reader.GetCellData(1).Value.ToString();

        // Assert
        id.Should().Be("42");
        item.Should().Be("widget");
    }

    [Fact]
    public async Task JsonLines_MoveNextAsync_PathAbsentInEveryRow_YieldsNothing()
    {
        // Arrange
        using FullAggregationRecordReader<JsonLinesBatchSourceReader> reader = BuildJsonLinesReader(["""{"other":1}""", """{"other":2}"""], KeyPath("orders"), ["id"]);

        // Act
        bool hasNext = await reader.MoveNextAsync(default);

        // Assert
        hasNext.Should().BeFalse();
    }

    [Fact]
    public async Task JsonLines_EvaluateFilters_NonMatchingFilter_ReturnsFalse()
    {
        // Arrange
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "world")];
        using FullAggregationRecordReader<JsonLinesBatchSourceReader> reader = BuildJsonLinesReader(["""{"v":"hello"}"""], KeyPath(), ["v"], filters);
        await reader.MoveNextAsync(default);

        // Act
        bool matched = reader.EvaluateFilters();

        // Assert
        matched.Should().BeFalse();
    }

    [Fact]
    public async Task JsonLines_MoveNextAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        FullAggregationRecordReader<JsonLinesBatchSourceReader> reader = BuildJsonLinesReader(["""{"id":1}"""], KeyPath(), ["id"]);
        reader.Dispose();

        // Act
        Func<Task<bool>> act = async () => await reader.MoveNextAsync(default);

        // Assert
        await act.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task JsonLines_MoveNextAsync_CancelledCallThenRetryWithLiveToken_ReturnsRecordsFromTheFirst()
    {
        // Arrange — the cancelled call must consume no record, so the retry resumes at the first one.
        using FullAggregationRecordReader<JsonLinesBatchSourceReader> reader = BuildJsonLinesReader(
            ["""{"orders":[{"id":1}]}""", """{"orders":[{"id":2}]}"""], KeyPath("orders"), ["id"]);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act: the cancelled call must happen before either retry.
        Func<Task<bool>> cancelled = async () => await reader.MoveNextAsync(cts.Token);

        // Assert
        await cancelled.Should().ThrowAsync<OperationCanceledException>();

        // Act
        bool second = await reader.MoveNextAsync(default);
        string firstValue = reader.GetCellData(0).Value.ToString();
        bool third = await reader.MoveNextAsync(default);
        string secondValue = reader.GetCellData(0).Value.ToString();
        bool fourth = await reader.MoveNextAsync(default);

        // Assert
        second.Should().BeTrue();
        firstValue.Should().Be("1");
        third.Should().BeTrue();
        secondValue.Should().Be("2");
        fourth.Should().BeFalse();
    }

    [Fact]
    public async Task MoveNextAsync_CancelledDuringABatchRead_PassesTheSameTokenToTheSource()
    {
        // Arrange
        using CancellationTokenSource cts = new();
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("id", "id")], []);
        using FullAggregationRecordReader<CancellingBatchSourceReader> reader =
            new(new CancellingBatchSourceReader(cts), KeyPath("orders"), ["id"], outputSchema);

        // Act
        Func<Task<bool>> act = async () => await reader.MoveNextAsync(cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task CurrentId_WithSkippedLinesAndFilteredItems_ReturnsLineAndItemNumbers()
    {
        // Arrange — the filter rejects the first item of each line; it still takes a number.
        using IRecordReader reader = BuildJsonLinesReader(
            ["", """{"orders":[{"id":1},{"id":2}]}""", "broken", """{"orders":[{"id":3},{"id":4},{"id":5}]}"""],
            KeyPath("orders"),
            ["id"],
            [new FilterSpec(0, ComparisonType.Number, FilterOperator.GreaterThan, "1")]);

        // Act
        List<string> ids = await DrainSelectedRecordIdsAsync(reader);

        // Assert
        ids.Should().Equal("Line 2, item 2", "Line 4, item 1", "Line 4, item 2", "Line 4, item 3");
    }

    [Fact]
    public async Task CurrentId_BeyondOneBatch_KeepsFileLineNumbers()
    {
        // Arrange — the blank first line shifts every line number, and 1100 rows span two batches.
        string[] lines = ["", .. Enumerable.Repeat("""{"id":1}""", 1100)];
        using IRecordReader reader = BuildJsonLinesReader(lines, KeyPath(), ["id"]);

        // Act
        List<string> ids = await DrainSelectedRecordIdsAsync(reader);

        // Assert
        ids.Should().HaveCount(1100);
        ids[999].Should().Be("Line 1001, item 1");
        ids[1000].Should().Be("Line 1002, item 1");
        ids[^1].Should().Be("Line 1101, item 1");
    }

    [Fact]
    public async Task CurrentId_SameRowPositionInNextBatch_RestartsItemNumber()
    {
        // Arrange — only the first row of each 1000-row batch yields a record, so both sit at position 1.
        string[] lines =
        [
            """{"orders":[{"id":1}]}""",
            .. Enumerable.Repeat("""{"other":1}""", 999),
            """{"orders":[{"id":2}]}""",
        ];
        using IRecordReader reader = BuildJsonLinesReader(lines, KeyPath("orders"), ["id"]);

        // Act
        List<string> ids = await DrainSelectedRecordIdsAsync(reader);

        // Assert
        ids.Should().Equal("Line 1, item 1", "Line 1001, item 1");
    }

    private static async Task<List<string>> DrainSelectedRecordIdsAsync(IRecordReader reader)
    {
        List<string> ids = [];
        while (await reader.MoveNextAsync(CancellationToken.None))
        {
            AddIfSelected(reader, ids);
        }

        return ids;
    }

    private static void AddIfSelected(IRecordReader reader, List<string> ids)
    {
        if (reader.EvaluateFilters())
        {
            ids.Add(reader.CurrentId);
        }
    }

    // Cancels mid-read, so only the token handed to this call can observe it.
    private readonly struct CancellingBatchSourceReader(CancellationTokenSource cts) : IBatchSourceReader
    {
        public string RowLabel => "Line";

        public NumberedRows ReadNextBatch(int fetch, CancellationToken ct)
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return new NumberedRows([], []);
        }

        public void Dispose()
        {
        }
    }

    private FullAggregationRecordReader<JsonLinesBatchSourceReader> BuildJsonLinesReader(
        IReadOnlyList<string> lines,
        IReadOnlyList<KeyPathSegment> keyPath,
        IReadOnlyList<string> columns) =>
        BuildJsonLinesReader(lines, keyPath, columns, []);

    private FullAggregationRecordReader<JsonLinesBatchSourceReader> BuildJsonLinesReader(
        IReadOnlyList<string> lines,
        IReadOnlyList<KeyPathSegment> keyPath,
        IReadOnlyList<string> columns,
        IReadOnlyList<FilterSpec> filters)
    {
        BatchOutputSchema outputSchema = new([.. columns.Select(c => new BatchOutputColumn(c, c))], filters);
        return new FullAggregationRecordReader<JsonLinesBatchSourceReader>(
            new JsonLinesBatchSourceReader(BuildRowReader(lines), new IssueCollector()), keyPath, columns, outputSchema);
    }

    private RowReader BuildRowReader(IReadOnlyList<string> lines)
    {
        string path = _tempFiles.ReservePath(".jsonl");
        File.WriteAllText(path, string.Join("\n", lines) + "\n");
        return new RowReader(path);
    }
}

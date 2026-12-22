using AwesomeAssertions;
using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Factories;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Models.Actions;
using Refedle.TestHelpers.IO;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed partial class FullAggregationRecordReaderTests : IDisposable
{
    private readonly TempFileCollection _tempFiles = new();

    public void Dispose() => _tempFiles.Dispose();

    [Fact]
    public async Task MoveNextAsync_IteratesEveryRecordAcrossBatchBoundaryThenStops()
    {
        // Arrange — 1501 rows exceed BatchSize (1000), forcing a second ReadBatch.
        string[] rows = [.. Enumerable.Range(0, 1501).Select(i => $$"""{"id":{{i}}}""")];
        using IRecordReader reader = await BuildReaderAsync(rows, KeyPath(), ["id"]);

        // Act
        (int count, string? lastId) = await DrainColumn0Async(reader);

        // Assert
        count.Should().Be(1501);
        lastId.Should().Be("1500");
    }

    [Fact]
    public async Task MoveNextAsync_DrillDownAcrossBatchBoundaries_ReturnsEveryRecordOnceInOrder()
    {
        // Arrange — 2,500 rows span three batches (1000 + 1000 + 500); each expands to two records.
        const int rowCount = 2_500;
        string[] rows = [.. Enumerable.Range(0, rowCount).Select(DrillDownRow)];
        using IRecordReader reader = await BuildReaderAsync(rows, KeyPath("orders"), ["orderId", "item"]);

        // Act
        List<string> records = await DrainColumnsAsync(reader, 2);

        // Assert
        records.Should().Equal(ExpectedDrillDownRecords(rowCount));
    }

    [Fact]
    public async Task MoveNextAsync_AfterExhaustion_KeepsReturningFalse()
    {
        // Arrange — a single child record: the first call consumes it and every later call returns false.
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(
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
    public async Task MoveNextAsync_FirstBatchYieldsNoRecords_ContinuesToLaterBatches()
    {
        // Arrange — the first 1000 rows have no "orders" key, so the reader must not stop at the empty batch.
        string[] rows =
        [
            .. Enumerable.Range(0, 1000).Select(i => $$"""{"other":{{i}}}"""),
            """{"orders":[{"id":1},{"id":2}]}""",
        ];
        using IRecordReader reader = await BuildReaderAsync(rows, KeyPath("orders"), ["id"]);

        // Act
        List<string> records = await DrainColumnsAsync(reader, 1);

        // Assert
        records.Should().Equal(["1", "2"]);
    }

    [Fact]
    public async Task GetCellData_DelegatesToTypedCellReaderByOutputColumn()
    {
        // Arrange
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(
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
    public async Task MoveNextAsync_WithZeroRowArray_ReturnsFalseWithoutReadingABatch()
    {
        // Arrange — "[]" indexes to zero rows; the reader must never call ReadBatch.
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync([], KeyPath(), ["id"]);

        // Act
        bool hasNext = await reader.MoveNextAsync(default);

        // Assert
        hasNext.Should().BeFalse();
    }

    [Fact]
    public async Task MoveNextAsync_PathAbsentInEveryRow_YieldsNothing()
    {
        // Arrange
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(["""{"other":1}""", """{"other":2}"""], KeyPath("orders"), ["id"]);

        // Act
        bool hasNext = await reader.MoveNextAsync(default);

        // Assert
        hasNext.Should().BeFalse();
    }

    [Fact]
    public async Task MoveNextAsync_WithCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(["""{"id":1}"""], KeyPath(), ["id"]);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act
        Func<Task<bool>> act = async () => await reader.MoveNextAsync(cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task EvaluateFilters_MatchingFilter_ReturnsTrue()
    {
        // Arrange
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "hello")];
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(["""{"v":"hello"}"""], KeyPath(), ["v"], filters);
        await reader.MoveNextAsync(default);

        // Act
        bool matched = reader.EvaluateFilters();

        // Assert
        matched.Should().BeTrue();
    }

    [Fact]
    public async Task EvaluateFilters_NonMatchingFilter_ReturnsFalse()
    {
        // Arrange
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "world")];
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(["""{"v":"hello"}"""], KeyPath(), ["v"], filters);
        await reader.MoveNextAsync(default);

        // Act
        bool matched = reader.EvaluateFilters();

        // Assert
        matched.Should().BeFalse();
    }

    [Fact]
    public async Task EvaluateFilters_NullJsonValue_ReturnsFalse()
    {
        // Arrange — JSON null has Null presence, which the reader rejects.
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.NotEquals, "a")];
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(["""{"v":null}"""], KeyPath(), ["v"], filters);
        await reader.MoveNextAsync(default);

        // Act
        bool matched = reader.EvaluateFilters();

        // Assert
        matched.Should().BeFalse();
    }

    [Theory]
    [InlineData("<null>")]
    [InlineData("<error>")]
    public async Task EvaluateFilters_LiteralPlaceholderString_IsEvaluatedAsRealValue(string literal)
    {
        // Arrange — the string is an ordinary value, so NotEquals "a" matches it
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.NotEquals, "a")];
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync([$$"""{"v":"{{literal}}"}"""], KeyPath(), ["v"], filters);
        await reader.MoveNextAsync(default);

        // Act
        bool matched = reader.EvaluateFilters();

        // Assert
        matched.Should().BeTrue();
    }

    [Fact]
    public async Task EvaluateFilters_FilterColumnMissingFromRecord_ReturnsFalse()
    {
        // Arrange — "v" is absent from the leaf object, so the cell has Missing presence, which the reader rejects.
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.NotEquals, "a")];
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(["""{"orders":[{"other":1}]}"""], KeyPath("orders"), ["v"], filters);
        await reader.MoveNextAsync(default);

        // Act
        bool matched = reader.EvaluateFilters();

        // Assert
        matched.Should().BeFalse();
    }

    [Fact]
    public async Task EvaluateFilters_FilterColumnAbsentFromInputSchema_IgnoresFilter()
    {
        // Arrange — a filter whose source index is not in the input schema is skipped, not failed.
        FilterSpec[] filters = [new(9, ComparisonType.Text, FilterOperator.Equals, "anything")];
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(["""{"v":"hello"}"""], KeyPath(), ["v"], filters);
        await reader.MoveNextAsync(default);

        // Act
        bool matched = reader.EvaluateFilters();

        // Assert
        matched.Should().BeTrue();
    }

    [Fact]
    public async Task MoveNextAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(["""{"id":1}"""], KeyPath(), ["id"]);
        reader.Dispose();

        // Act
        Func<Task<bool>> act = async () => await reader.MoveNextAsync(default);

        // Assert
        await act.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task GetCellData_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(["""{"id":1}"""], KeyPath(), ["id"]);
        await reader.MoveNextAsync(default);
        reader.Dispose();

        // Act
        Action act = () => { _ = reader.GetCellData(0); };

        // Assert
        act.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public async Task EvaluateFilters_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await BuildReaderAsync(["""{"id":1}"""], KeyPath(), ["id"]);
        await reader.MoveNextAsync(default);
        reader.Dispose();

        // Act
        Func<bool> act = () => reader.EvaluateFilters();

        // Assert
        act.Should().Throw<ObjectDisposedException>();
    }

    // Drains the reader without a loop in the test body (testing rules forbid control flow there).
    [Fact]
    public async Task CurrentId_WithJsonArray_ReturnsElementAndItemNumbers()
    {
        // Arrange — the second element has no items, so it takes a number but yields no record.
        using IRecordReader reader = await BuildReaderAsync(
            ["""{"orders":[{"id":1},{"id":2}]}""", """{"other":1}""", """{"orders":[{"id":3}]}"""],
            KeyPath("orders"),
            ["id"]);

        // Act
        List<string> ids = await DrainSelectedRecordIdsAsync(reader);

        // Assert
        ids.Should().Equal("Element 1, item 1", "Element 1, item 2", "Element 3, item 1");
    }

    // The boxed IRecordReader keeps the mutating struct's cursor state across calls.
    private static async Task<(int count, string lastColumn0)> DrainColumn0Async(IRecordReader reader)
    {
        int count = 0;
        string last = "";
        while (await reader.MoveNextAsync(default))
        {
            count++;
            last = reader.GetCellData(0).Value.ToString();
        }

        return (count, last);
    }

    private static async Task<List<string>> DrainColumnsAsync(IRecordReader reader, int columnCount)
    {
        List<string> records = [];
        while (await reader.MoveNextAsync(default))
        {
            records.Add(string.Join("|", Enumerable.Range(0, columnCount)
                .Select(i => reader.GetCellData(i).Value.ToString())));
        }

        return records;
    }

    // Two children per row whose ids encode the row, so a duplicated, dropped or reordered
    // row or child shows up as a different sequence.
    private static string DrillDownRow(int i) =>
        $$"""{"id":{{i}},"orders":[{"orderId":{{i * 2}},"item":"a{{i}}"},{"orderId":{{(i * 2) + 1}},"item":"b{{i}}"}]}""";

    private static IEnumerable<string> ExpectedDrillDownRecords(int rowCount) =>
        Enumerable.Range(0, rowCount).SelectMany(i => new[] { $"{i * 2}|a{i}", $"{(i * 2) + 1}|b{i}" });

    private static IReadOnlyList<KeyPathSegment> KeyPath(params string[] segments)
        => [.. segments.Select(static s => new KeyPathSegment(s, KeyPathSegmentKind.Key))];

    private Task<FullAggregationRecordReader<JsonArrayBatchSourceReader>> BuildReaderAsync(
        IReadOnlyList<string> rows,
        IReadOnlyList<KeyPathSegment> keyPath,
        IReadOnlyList<string> columns) =>
        BuildReaderAsync(rows, keyPath, columns, []);

    private async Task<FullAggregationRecordReader<JsonArrayBatchSourceReader>> BuildReaderAsync(
        IReadOnlyList<string> rows,
        IReadOnlyList<KeyPathSegment> keyPath,
        IReadOnlyList<string> columns,
        IReadOnlyList<FilterSpec> filters)
    {
        string path = _tempFiles.ReservePath(".json");
        File.WriteAllText(path, $"[{string.Join(",", rows)}]");

        BatchOutputSchema outputSchema = new([.. columns.Select(c => new BatchOutputColumn(c, c))], filters);
        return await new JsonArrayRecordReaderFactory().CreateAsync(
            path, keyPath, columns, outputSchema, new TestAppLogger(), new IssueCollector(), CancellationToken.None);
    }
}

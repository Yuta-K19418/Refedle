using AwesomeAssertions;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Models.Actions;
using Refedle.Tests.Engine.Filtering;

namespace Refedle.Tests.Engine.IO.JsonLines;

public sealed class FilterRowIndexerTests : IDisposable
{
    private readonly string _testFilePath;

    public FilterRowIndexerTests()
    {
        _testFilePath = Path.Combine(
            Path.GetTempPath(),
            $"jsonlinesFilterRowIndexer_{Guid.NewGuid()}.jsonl"
        );
    }

    public void Dispose()
    {
        if (File.Exists(_testFilePath))
        {
            File.Delete(_testFilePath);
        }
    }

    [Fact]
    public async Task BuildIndexAsync_NumberFilterGreaterThan_ComparesExponentNotationAsFloat()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Number, FilterOperator.GreaterThan, "999");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(
            ["{\"value\": 1e3}", "{\"value\": 1000}", "{\"value\": 1.0}"],
            spec
        );

        // Assert — "1e3" falls back to a double comparison and matches, as does the plain
        // "1000"; "1.0" parses as 1.0, which is not greater than 999
        filterIndexer.TotalMatchedRows.Should().Be(2);
        filterIndexer.GetSourceRow(0).Should().Be(0);
        filterIndexer.GetSourceRow(1).Should().Be(1);
    }

    [Fact]
    public async Task BuildIndexAsync_NumberFilterGreaterThanOrEqual_ComparesDecimalNotationAsFloat()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Number, FilterOperator.GreaterThanOrEqual, "1");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(
            ["{\"value\": 1.0}", "{\"value\": 1}"],
            spec
        );

        // Assert — "1.0" falls back to a double comparison and matches, as does the plain "1"
        filterIndexer.TotalMatchedRows.Should().Be(2);
        filterIndexer.GetSourceRow(0).Should().Be(0);
        filterIndexer.GetSourceRow(1).Should().Be(1);
    }

    [Fact]
    public async Task BuildIndexAsync_TextEqualsFilter_MatchesRawTokenText()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.Equals, "1.50");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(["{\"value\": 1.50}"], spec);

        // Assert — string operators compare against the raw token text
        filterIndexer.TotalMatchedRows.Should().Be(1);
    }

    [Fact]
    public async Task BuildIndexAsync_TextEqualsFilter_NormalizedText_DoesNotMatchRawToken()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.Equals, "1.5");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(["{\"value\": 1.50}"], spec);

        // Assert — the normalized spelling no longer matches the raw "1.50" token
        filterIndexer.TotalMatchedRows.Should().Be(0);
    }

    [Fact]
    public async Task BuildIndexAsync_FloatingPointFilter_ComparesRawTokensNumerically()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Number, FilterOperator.GreaterThan, "1.4");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(
            ["{\"value\": 1.50}", "{\"value\": 1.4}", "{\"value\": 1e3}"],
            spec
        );

        // Assert — "1.50" and "1e3" still compare numerically; the boundary "1.4" is excluded
        filterIndexer.TotalMatchedRows.Should().Be(2);
        filterIndexer.GetSourceRow(0).Should().Be(0);
        filterIndexer.GetSourceRow(1).Should().Be(2);
    }

    [Fact]
    public async Task BuildIndexAsync_TimestampFilterGreaterThan_MatchesLaterTimestamps()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Timestamp, FilterOperator.GreaterThan, "2024-06-15");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(
            [
                "{\"value\": \"2024-06-16\"}",
                "{\"value\": \"2024-06-14\"}",
                "{\"value\": \"2024-06-15\"}",
                "{\"value\": \"not-a-date\"}",
                "{\"value\": 45}",
                "{\"value\": \"2024-06-15T00:00:01\"}",
            ],
            spec
        );

        // Assert — only the strictly later timestamps match; the boundary row is excluded
        filterIndexer.TotalMatchedRows.Should().Be(2);
        filterIndexer.GetSourceRow(0).Should().Be(0);
        filterIndexer.GetSourceRow(1).Should().Be(5);
    }

    [Theory]
    [InlineData("{\"value\": null}")]
    [InlineData("{\"other\": 1}")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-json")]
    public async Task BuildIndexAsync_RowWithoutUsableCell_IsExcluded(string line)
    {
        // Arrange — a row whose cell is null, absent or unreadable is excluded before evaluation,
        // whatever the operator is
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.NotEquals, "a");

        // Act — the second line is a valid row, so even an empty first line is provably scanned
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(
            [line, "{\"value\": \"b\"}"],
            spec
        );

        // Assert — only the valid row remains, at its unshifted source position
        filterIndexer.TotalMatchedRows.Should().Be(1);
        filterIndexer.GetSourceRow(0).Should().Be(1);
    }

    [Theory]
    [InlineData(FilterOperator.NotEquals, "a")]
    [InlineData(FilterOperator.NotContains, "a")]
    [InlineData(FilterOperator.Equals, "<null>")]
    [InlineData(FilterOperator.Contains, "null")]
    [InlineData(FilterOperator.StartsWith, "<")]
    [InlineData(FilterOperator.EndsWith, ">")]
    public async Task BuildIndexAsync_NullCell_IsExcludedForEveryStringOperator(
        FilterOperator op, string filterValue)
    {
        // Arrange — a null cell is excluded before evaluation whatever the operator is,
        // even for operators whose text would match "<null>"
        FilterSpec spec = new(0, ComparisonType.Text, op, filterValue);

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(["{\"value\": null}"], spec);

        // Assert — the null row is excluded even for operators whose text would match
        filterIndexer.TotalMatchedRows.Should().Be(0);
    }

    [Fact]
    public async Task BuildIndexAsync_ExcludedRowsBetweenValidRows_KeepsSourceRowIndices()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.NotEquals, "a");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(
            ["{\"value\": \"b\"}", "{\"value\": null}", "", "{\"value\": \"c\"}"],
            spec
        );

        // Assert — the excluded rows stay out of the index without shifting source rows
        filterIndexer.TotalMatchedRows.Should().Be(2);
        filterIndexer.GetSourceRow(0).Should().Be(0);
        filterIndexer.GetSourceRow(1).Should().Be(3);
    }

    [Fact]
    public async Task BuildIndexAsync_EmptyStringCell_IsEvaluated()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.NotEquals, "a");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(["{\"value\": \"\"}"], spec);

        // Assert — an empty string cell is a value, so it is still evaluated
        filterIndexer.TotalMatchedRows.Should().Be(1);
        filterIndexer.GetSourceRow(0).Should().Be(0);
    }

    [Fact]
    public async Task BuildIndexAsync_ColumnIndexOutsideColumnNames_EvaluatesAsEmptyString()
    {
        // Arrange
        FilterSpec spec = new(1, ComparisonType.Text, FilterOperator.NotEquals, "a");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(["{\"value\": \"a\"}"], spec);

        // Assert — a column outside the column names is not read; it is evaluated as an empty string
        filterIndexer.TotalMatchedRows.Should().Be(1);
        filterIndexer.GetSourceRow(0).Should().Be(0);
    }

    [Theory]
    [InlineData(FilterOperator.NotEquals, "a", 2)]
    [InlineData(FilterOperator.NotContains, "a", 2)]
    [InlineData(FilterOperator.Equals, "<null>", 1)]
    [InlineData(FilterOperator.Equals, "<error>", 1)]
    [InlineData(FilterOperator.Contains, "null", 1)]
    [InlineData(FilterOperator.StartsWith, "<", 2)]
    [InlineData(FilterOperator.EndsWith, ">", 2)]
    public async Task BuildIndexAsync_LiteralNullOrErrorString_IsEvaluatedAsRealValue(
        FilterOperator op, string filterValue, int expectedMatches)
    {
        // Arrange — the strings "<null>" and "<error>" are ordinary values, not placeholders
        FilterSpec spec = new(0, ComparisonType.Text, op, filterValue);

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(
            ["{\"value\": \"<null>\"}", "{\"value\": \"<error>\"}"],
            spec
        );

        // Assert
        filterIndexer.TotalMatchedRows.Should().Be(expectedMatches);
    }

    [Fact]
    public async Task BuildIndexAsync_LiteralStringsBesideNullAndMissing_KeepsOnlyRealValues()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.NotEquals, "a");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(
            [
                "{\"value\": \"<null>\"}",
                "{\"value\": null}",
                "{\"other\": 1}",
                "{\"value\": \"<error>\"}",
                "not-json",
            ],
            spec
        );

        // Assert — only the two literal-string rows remain, at their source positions
        filterIndexer.TotalMatchedRows.Should().Be(2);
        filterIndexer.GetSourceRow(0).Should().Be(0);
        filterIndexer.GetSourceRow(1).Should().Be(3);
    }

    [Theory]
    [InlineData("x", 1, 0)]
    [InlineData("", 0, -1)]
    public async Task BuildIndexAsync_EmptyColumnName_MatchesOnlyRowsHoldingAValue(
        string filterValue, int expectedMatches, int expectedFirstRow)
    {
        // Arrange — "" is a valid JSON property name; null and an absent property are excluded
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.Equals, filterValue);

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(
            ["{\"\":\"x\"}", "{\"\":\"y\"}", "{\"\":null}", "{\"other\":1}"],
            spec,
            columnName: []
        );

        // Assert
        filterIndexer.TotalMatchedRows.Should().Be(expectedMatches);
        filterIndexer.GetSourceRow(0).Should().Be(expectedFirstRow);
    }

    [Fact]
    public async Task BuildIndexAsync_EmptyColumnNameHoldingEmptyString_MatchesEqualsEmpty()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.Equals, "");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync(
            ["{\"\":\"\"}", "{\"\":\"x\"}"],
            spec,
            columnName: []
        );

        // Assert
        filterIndexer.TotalMatchedRows.Should().Be(1);
        filterIndexer.GetSourceRow(0).Should().Be(0);
    }

    [Theory]
    [InlineData("{\"value\":1} garbage")]
    [InlineData("{\"value\":1,\"b\":")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("[1]")]
    [InlineData("12")]
    public async Task BuildIndexAsync_InvalidLine_IsExcludedEvenWhenTheTargetCellMatches(string line)
    {
        // Arrange — the damage follows the filtered column
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.Equals, "1");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync([line, "{\"value\":1}"], spec);

        // Assert
        filterIndexer.TotalMatchedRows.Should().Be(1);
        filterIndexer.GetSourceRow(0).Should().Be(1);
    }

    [Fact]
    public async Task BuildIndexAsync_InvalidUtf8AfterTheTargetCell_ExcludesTheLineAndKeepsCrlfRows()
    {
        // Arrange
        await File.WriteAllBytesAsync(
            _testFilePath,
            [
                .. "{\"value\":1,\"b\":\""u8, 0xFF, .. "\"}\n"u8,
                .. "{\"value\":1,\"b"u8, 0xFF, .. "\":2}\n"u8,
                .. "{\"value\":1}  \r\n"u8,
            ]);
        RowIndexer rowIndexer = new(_testFilePath);
        rowIndexer.BuildIndex();
        FilterRowIndexer filterIndexer = new(
            rowIndexer,
            _testFilePath,
            ["value"u8.ToArray()],
            [new FilterSpec(0, ComparisonType.Text, FilterOperator.Equals, "1")]);

        // Act
        await filterIndexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        filterIndexer.TotalMatchedRows.Should().Be(1);
        filterIndexer.GetSourceRow(0).Should().Be(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-json")]
    public async Task BuildIndexAsync_InvalidLineWithColumnIndexOutsideColumnNames_IsExcluded(string line)
    {
        // Arrange — no cell is read for this filter, so only the line check can exclude the row
        FilterSpec spec = new(1, ComparisonType.Text, FilterOperator.Equals, "");

        // Act
        FilterRowIndexer filterIndexer = await BuildFilterIndexAsync([line, "{\"value\":1}"], spec);

        // Assert
        filterIndexer.TotalMatchedRows.Should().Be(1);
        filterIndexer.GetSourceRow(0).Should().Be(1);
    }

    private async Task<FilterRowIndexer> BuildFilterIndexAsync(
        IReadOnlyList<string> lines,
        FilterSpec spec,
        byte[]? columnName = null
    )
    {
        await File.WriteAllLinesAsync(_testFilePath, lines);
        RowIndexer rowIndexer = new(_testFilePath);
        rowIndexer.BuildIndex();
        FilterRowIndexer filterIndexer = new(
            rowIndexer,
            _testFilePath,
            [columnName ?? "value"u8.ToArray()],
            [spec]
        );
        await filterIndexer.BuildIndexAsync(CancellationToken.None);
        return filterIndexer;
    }

    private async Task<(FilterRowIndexer FilterIndexer, List<(int scannedRows, int totalRows)> Events)>
        CreateFilterIndexerAsync(IReadOnlyList<string> lines, FilterSpec spec)
    {
        await File.WriteAllLinesAsync(_testFilePath, lines);
        RowIndexer rowIndexer = new(_testFilePath);
        rowIndexer.BuildIndex();
        FilterRowIndexer filterIndexer = new(
            rowIndexer,
            _testFilePath,
            ["value"u8.ToArray()],
            [spec]
        );
        List<(int scannedRows, int totalRows)> events = [];
        filterIndexer.ProgressChanged += (scannedRows, totalRows) => events.Add((scannedRows, totalRows));
        return (filterIndexer, events);
    }

    private Task<(FilterRowIndexer FilterIndexer, List<(int scannedRows, int totalRows)> Events)>
        CreateMatchingFilterIndexerAsync(int rowCount) =>
        CreateFilterIndexerAsync(
            [.. Enumerable.Range(0, rowCount).Select(static _ => "{\"value\": 1}")],
            new FilterSpec(0, ComparisonType.Text, FilterOperator.Equals, "1")
        );

    [Fact]
    public async Task BuildIndexAsync_WithSingleBatch_FiresProgressChangedOnceWithFinalCounts()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.Equals, "1.50");
        (FilterRowIndexer? filterIndexer, List<(int scannedRows, int totalRows)>? events) =
            await CreateFilterIndexerAsync(["{\"value\": 1.50}", "{\"value\": 1.4}"], spec);

        // Act
        await filterIndexer.BuildIndexAsync(CancellationToken.None);

        // Assert — the single batch is the final batch, so it always notifies with the full counts
        events.Should().ContainSingle().Which.Should().Be((2, 2));
    }

    [Fact]
    public async Task BuildIndexAsync_WithMultipleBatches_ProgressReportsEveryBatchBoundary()
    {
        // Arrange
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.Equals, "1");
        string[] lines = [.. Enumerable.Range(0, 2500).Select(static _ => "{\"value\": 1}")];
        (FilterRowIndexer? filterIndexer, List<(int scannedRows, int totalRows)>? events) = await CreateFilterIndexerAsync(lines, spec);

        // Act
        await filterIndexer.BuildIndexAsync(CancellationToken.None);

        // Assert — each batch advances the scan by more than 1% of the total, so all of them notify
        events.Should().Equal((1000, 2500), (2000, 2500), (2500, 2500));
        filterIndexer.TotalMatchedRows.Should().Be(2500);
    }

    [Fact]
    public async Task BuildIndexAsync_WithManyRows_SkipsBatchesBelowOnePercentAndReportsShortFinalBatch()
    {
        // Arrange — each 1000-row batch is below 1% of 150001 rows, so some batches are skipped
        (FilterRowIndexer? filterIndexer, List<(int scannedRows, int totalRows)>? events) = await CreateMatchingFilterIndexerAsync(150_001);

        // Act
        await filterIndexer.BuildIndexAsync(CancellationToken.None);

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
        FilterSpec spec = new(0, ComparisonType.Text, FilterOperator.Equals, "1");
        (FilterRowIndexer? filterIndexer, List<(int scannedRows, int totalRows)>? events) = await CreateFilterIndexerAsync([], spec);

        // Act
        await filterIndexer.BuildIndexAsync(CancellationToken.None);

        // Assert — no rows means no batch, so no progress notification fires
        events.Should().BeEmpty();
        filterIndexer.TotalMatchedRows.Should().Be(0);
    }

    [Theory]
    [InlineData(999)]
    [InlineData(1000)]
    [InlineData(1001)]
    public async Task BuildIndexAsync_AtBatchBoundary_ReportsFinalCountsAndMatchesEveryRow(int rowCount)
    {
        // Arrange
        (FilterRowIndexer? filterIndexer, List<(int scannedRows, int totalRows)>? events) = await CreateMatchingFilterIndexerAsync(rowCount);

        // Act
        await filterIndexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        events[^1].Should().Be((rowCount, rowCount));
        filterIndexer.TotalMatchedRows.Should().Be(rowCount);
        filterIndexer.GetSourceRow(rowCount - 1).Should().Be(rowCount - 1);
    }

    [Fact]
    public async Task BuildIndexAsync_WhenCanceledAfterFirstProgress_ThrowsWithoutFurtherProgress()
    {
        // Arrange
        (FilterRowIndexer? filterIndexer, List<(int scannedRows, int totalRows)>? events) = await CreateMatchingFilterIndexerAsync(2500);
        using CancellationTokenSource cts = new();
        filterIndexer.ProgressChanged += (_, _) => cts.Cancel();

        // Act
        Func<Task> act = async () => await filterIndexer.BuildIndexAsync(cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        events.Should().Equal((1000, 2500));
    }

    [Fact]
    public async Task BuildIndexAsync_WhenCanceledWhileYielded_ThrowsWithoutReportingProgress()
    {
        // Arrange — a single batch is the final one, which would always notify if not guarded
        (FilterRowIndexer? filterIndexer, List<(int scannedRows, int totalRows)>? events) = await CreateMatchingFilterIndexerAsync(2);
        using CancellationTokenSource cts = new();
        YieldCapturingSynchronizationContext context = new();
        Task scan = context.Start(() => filterIndexer.BuildIndexAsync(cts.Token));

        // Act — cancel while the scan is suspended at the yield, then resume it
        cts.Cancel();
        context.RunNext();
        Func<Task> act = async () => await scan;

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        events.Should().BeEmpty();
    }
}

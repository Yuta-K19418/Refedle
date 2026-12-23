using AwesomeAssertions;
using Refedle.App.Cli.Commands.Apply;

namespace Refedle.Tests.App.Cli.Commands.Apply;

public sealed class IssueReporterTests
{
    // -------------------------------------------------------------------------
    // ReportAsync — no issues
    // -------------------------------------------------------------------------

    [Fact]
    public async Task ReportAsync_WithNoCellIssues_WritesNoWarnings()
    {
        // Arrange
        TestAppLogger logger = new();

        // Act
        await IssueReporter.ReportAsync([], hasMoreCellIssues: false, skippedRowCount: 0, logger);

        // Assert
        logger.Warnings.Should().BeEmpty();
    }

    // -------------------------------------------------------------------------
    // ReportAsync — entry rendering
    // -------------------------------------------------------------------------

    [Fact]
    public async Task ReportAsync_WithCellIssueHavingRawValue_WritesHeaderAndEntryWithQuotedValue()
    {
        // Arrange
        TestAppLogger logger = new();
        CellIssue[] issues =
        [
            new CellIssue("Row 3", "date", "not-a-date", "not recognized as a timestamp"),
        ];

        // Act
        await IssueReporter.ReportAsync(issues, hasMoreCellIssues: false, skippedRowCount: 0, logger);

        // Assert
        logger.Warnings.Should().Equal(
            "Some source cells could not be processed as specified:",
            "Row 3, column \"date\": not recognized as a timestamp (\"not-a-date\")");
    }

    [Fact]
    public async Task ReportAsync_WithCellIssueHavingEmptyRawValue_OmitsTheValueFromTheEntry()
    {
        // Arrange — unreadable source cells carry no text to show.
        TestAppLogger logger = new();
        CellIssue[] issues =
        [
            new CellIssue("Row 4", "date", "", "unreadable source value"),
        ];

        // Act
        await IssueReporter.ReportAsync(issues, hasMoreCellIssues: false, skippedRowCount: 0, logger);

        // Assert
        logger.Warnings.Should().Equal(
            "Some source cells could not be processed as specified:",
            "Row 4, column \"date\": unreadable source value");
    }

    [Fact]
    public async Task ReportAsync_WithMultipleCellIssues_WritesOneEntryPerIssueInOrder()
    {
        // Arrange
        TestAppLogger logger = new();
        CellIssue[] issues =
        [
            new CellIssue("Row 1", "a", "x", "reason 1"),
            new CellIssue("Row 2", "b", "y", "reason 2"),
        ];

        // Act
        await IssueReporter.ReportAsync(issues, hasMoreCellIssues: false, skippedRowCount: 0, logger);

        // Assert
        logger.Warnings.Should().HaveCount(3);
        logger.Warnings[1].Should().Contain("Row 1");
        logger.Warnings[2].Should().Contain("Row 2");
    }

    // -------------------------------------------------------------------------
    // ReportAsync — overflow indicator
    // -------------------------------------------------------------------------

    [Fact]
    public async Task ReportAsync_WithHasMoreCellIssues_ClosesWithMoreThanCapIndicator()
    {
        // Arrange
        TestAppLogger logger = new();
        CellIssue[] issues =
        [
            new CellIssue("Row 1", "date", "not-a-date", "not recognized as a timestamp"),
        ];

        // Act
        await IssueReporter.ReportAsync(issues, hasMoreCellIssues: true, skippedRowCount: 0, logger);

        // Assert — no exact overflow count, only the "more than N" indicator.
        logger.Warnings.Should().HaveCount(3);
        logger.Warnings[^1].Should().Be(
            $"More than {Issue.MaxReportedIssues} source cells could not be processed; only the first {Issue.MaxReportedIssues} are listed.");
    }

    // -------------------------------------------------------------------------
    // ReportAsync — skipped rows
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(1, "Skipped 1 row in total.")]
    [InlineData(2, "Skipped 2 rows in total.")]
    [InlineData(100, "Skipped 100 rows in total.")]
    [InlineData(101, "Skipped 101 rows in total; only the first 100 are listed.")]
    public async Task ReportAsync_WithSkippedRows_ClosesWithTheTotal(long skippedRowCount, string expectedTotal)
    {
        // Arrange
        TestAppLogger logger = new();
        RowIssue[] issues = [new RowIssue("Line 3", RowIssue.BlankOrInvalidJsonReason)];

        // Act
        await IssueReporter.ReportAsync(issues, hasMoreCellIssues: false, skippedRowCount, logger);

        // Assert
        logger.Warnings.Should().Equal(
            "Some JSON Lines rows were skipped:",
            "Line 3: skipped because it is blank or not valid JSON",
            expectedTotal);
    }

    [Fact]
    public async Task ReportAsync_WithSkippedRowsAndCellIssues_WritesRowsBeforeCells()
    {
        // Arrange
        TestAppLogger logger = new();
        Issue[] issues =
        [
            new CellIssue("Line 1", "date", "x", "reason"),
            new RowIssue("Line 2", RowIssue.NotJsonObjectReason),
        ];

        // Act
        await IssueReporter.ReportAsync(issues, hasMoreCellIssues: false, skippedRowCount: 1, logger);

        // Assert
        logger.Warnings.Should().Equal(
            "Some JSON Lines rows were skipped:",
            "Line 2: skipped because it is not a JSON object",
            "Skipped 1 row in total.",
            "Some source cells could not be processed as specified:",
            "Line 1, column \"date\": reason (\"x\")");
    }
}

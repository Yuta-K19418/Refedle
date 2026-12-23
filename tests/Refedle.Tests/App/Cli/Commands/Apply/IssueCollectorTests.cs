using AwesomeAssertions;
using Refedle.App.Cli.Commands.Apply;

namespace Refedle.Tests.App.Cli.Commands.Apply;

public sealed class IssueCollectorTests
{
    [Theory]
    [InlineData(100, 100)]
    [InlineData(101, 100)]
    public void AddSkippedLine_AroundTheCap_ListsUpToTheCapAndCountsEveryLine(int lineCount, int expectedListed)
    {
        // Arrange
        IssueCollector collector = new();

        // Act
        AddSkippedLines(collector, lineCount);

        // Assert
        collector.Issues.Should().HaveCount(expectedListed);
        collector.SkippedRowCount.Should().Be(lineCount);
    }

    [Fact]
    public void AddSkippedLine_WhenCellIssuesAreCapped_StillListsTheLine()
    {
        // Arrange
        IssueCollector collector = new();
        AddCellIssues(collector, 101);

        // Act
        collector.AddSkippedLine(7, RowIssue.NotJsonObjectReason);

        // Assert
        collector.HasMoreCellIssues.Should().BeTrue();
        collector.Issues.OfType<RowIssue>().Should().Equal(new RowIssue("Line 7", RowIssue.NotJsonObjectReason));
    }

    [Fact]
    public void AddCellIssue_WhenSkippedLinesAreCapped_StillListsTheCell()
    {
        // Arrange
        IssueCollector collector = new();
        AddSkippedLines(collector, 101);
        CellIssue cell = new("Line 102", "date", "bad", "reason");

        // Act
        bool reserved = collector.TryReserveCellIssue();
        collector.AddCellIssue(cell);

        // Assert
        reserved.Should().BeTrue();
        collector.HasMoreCellIssues.Should().BeFalse();
        collector.Issues.OfType<CellIssue>().Should().Equal(cell);
        collector.SkippedRowCount.Should().Be(101);
    }

    private static void AddSkippedLines(IssueCollector collector, int count)
    {
        foreach (int lineNumber in Enumerable.Range(1, count))
        {
            collector.AddSkippedLine(lineNumber, RowIssue.BlankOrInvalidJsonReason);
        }
    }

    private static void AddCellIssues(IssueCollector collector, int count)
    {
        foreach (int row in Enumerable.Range(1, count).Where(_ => collector.TryReserveCellIssue()))
        {
            collector.AddCellIssue(new CellIssue($"Row {row}", "a", "x", "reason"));
        }
    }
}

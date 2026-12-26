using AwesomeAssertions;
using Refedle.App;
using Refedle.App.Cli.Commands.Apply;
using Refedle.Engine.Filtering;
using Refedle.Engine.Models.Actions;

namespace Refedle.Tests.App.Cli.Commands.Apply;

// Strict runs: the first issue ends the run with a failure and no further rows are processed.
public sealed partial class RecordProcessorTests
{
    [Fact]
    public async Task ProcessAsync_StrictWithCellIssue_FailsAfterThatRow()
    {
        // Arrange
        List<string[]> writtenRecords = [];
        bool writtenFooter = false;
        TestRecordReader reader = new([["2024-03-15"], ["bad1"], ["bad2"]], []);
        TestRecordWriter writer = new(null, (record) => writtenRecords.Add([.. record]), () => writtenFooter = true);

        // Act
        BatchRunResult result = await RecordProcessor.ProcessAsync(reader, writer, _dateColumnWithFormat, new IssueCollector(isStrict: true), default);

        // Assert
        result.ExitCode.Should().Be(ExitCode.Failure);
        result.Issues.Should().ContainSingle().Which.Id.Should().Be("Row 2");
        writtenRecords.Should().HaveCount(2);
        writtenFooter.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public async Task ProcessAsync_StrictWithRowSkippedDuringRead_FailsBeforeWritingTheNextRow(
        int skippedBeforeIndex, int expectedWrittenCount)
    {
        // Arrange
        List<string[]> writtenRecords = [];
        IssueCollector collector = new(isStrict: true);
        TestRecordReader reader = new(
            [["a"], ["b"], ["c"]],
            [],
            moveNextCallback: AddSkippedLineAt(collector, skippedBeforeIndex));
        TestRecordWriter writer = new(null, (record) => writtenRecords.Add([.. record]));

        // Act
        BatchRunResult result = await RecordProcessor.ProcessAsync(reader, writer, _oneColumn, collector, default);

        // Assert
        result.ExitCode.Should().Be(ExitCode.Failure);
        result.SkippedRowCount.Should().Be(1);
        writtenRecords.Should().HaveCount(expectedWrittenCount);
    }

    [Fact]
    public async Task ProcessAsync_StrictWithRowSkippedAfterLastRow_Fails()
    {
        // Arrange
        List<string[]> writtenRecords = [];
        bool writtenFooter = false;
        IssueCollector collector = new(isStrict: true);
        TestRecordReader reader = new([["a"]], [], moveNextCallback: AddSkippedLineAt(collector, 1));
        TestRecordWriter writer = new(null, (record) => writtenRecords.Add([.. record]), () => writtenFooter = true);

        // Act
        BatchRunResult result = await RecordProcessor.ProcessAsync(reader, writer, _oneColumn, collector, default);

        // Assert
        result.ExitCode.Should().Be(ExitCode.Failure);
        result.SkippedRowCount.Should().Be(1);
        writtenRecords.Should().ContainSingle();
        writtenFooter.Should().BeFalse();
    }

    [Fact]
    public async Task ProcessAsync_StrictWithRowSkippedBeforeFilteredOutRow_Fails()
    {
        // Arrange
        List<FilterSpec> filters =
        [
            new(SourceColumnIndex: 0, ComparisonType.Text, FilterOperator.Equals, "keep"),
        ];
        int readCount = 0;
        IssueCollector collector = new(isStrict: true);
        Action<int> addSkippedLine = AddSkippedLineAt(collector, 0);
        TestRecordReader reader = new(
            [["drop"], ["keep"]],
            filters,
            moveNextCallback: index =>
            {
                readCount++;
                addSkippedLine(index);
            });
        TestRecordWriter writer = new();

        // Act
        BatchRunResult result = await RecordProcessor.ProcessAsync(reader, writer, _oneColumn, collector, default);

        // Assert
        result.ExitCode.Should().Be(ExitCode.Failure);
        readCount.Should().Be(1);
    }

    [Fact]
    public async Task ProcessAsync_StrictWithoutIssues_SucceedsAndWritesEveryRow()
    {
        // Arrange
        List<string[]> writtenRecords = [];
        TestRecordReader reader = new([["2024-03-15"], ["2024-03-16"]], []);
        TestRecordWriter writer = new(null, (record) => writtenRecords.Add([.. record]));

        // Act
        BatchRunResult result = await RecordProcessor.ProcessAsync(reader, writer, _dateColumnWithFormat, new IssueCollector(isStrict: true), default);

        // Assert
        result.ExitCode.Should().Be(ExitCode.Success);
        writtenRecords.Should().HaveCount(2);
    }

    [Fact]
    public async Task ProcessAsync_NotStrictWithIssues_SucceedsAndWritesEveryRow()
    {
        // Arrange
        List<string[]> writtenRecords = [];
        IssueCollector collector = new(isStrict: false);
        TestRecordReader reader = new([["bad1"], ["bad2"]], [], moveNextCallback: AddSkippedLineAt(collector, 2));
        TestRecordWriter writer = new(null, (record) => writtenRecords.Add([.. record]));

        // Act
        BatchRunResult result = await RecordProcessor.ProcessAsync(reader, writer, _dateColumnWithFormat, collector, default);

        // Assert
        result.ExitCode.Should().Be(ExitCode.Success);
        result.Issues.Should().HaveCount(3);
        writtenRecords.Should().HaveCount(2);
    }

    private static Action<int> AddSkippedLineAt(IssueCollector collector, int rowIndex) => index =>
    {
        if (index == rowIndex)
        {
            collector.AddSkippedLine(index + 1, RowIssue.BlankOrInvalidJsonReason);
        }
    };
}

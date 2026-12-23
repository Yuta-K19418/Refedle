using AwesomeAssertions;
using Refedle.App;
using Refedle.App.Cli;
using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.Parsing;

namespace Refedle.Tests.App.Cli.Commands.Apply;

// End-of-run warning coverage: issues collected by the pipeline are reported once,
// only after a successful run has published its output.
public sealed partial class RunnerTests
{
    [Fact]
    public async Task RunAsync_WhenDispatcherSucceedsWithCellIssues_WarningsFollowPublishedOutput()
    {
        // Arrange
        string inputFile = CreateTestFile("input.csv", TestCsvContent);
        string recipeFile = CreateTestFile("recipe.yaml", "name: Empty\nactions: []");
        string outputFile = Path.Combine(_testDir, "output.csv");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile };
        TestAppLogger logger = new();
        TestFormatDispatcher dispatcher = new(
            issues: [new CellIssue("Row 3", "age", "twenty", "not recognized as a timestamp")]);

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, dispatcher, new TempOutputPathProvider(), new TestStatusReporter());

        // Assert — the output is published and the issues are reported after it.
        exitCode.Should().Be(ExitCode.Success);
        logger.Errors.Should().BeEmpty();
        File.Exists(outputFile).Should().BeTrue();
        (await File.ReadAllTextAsync(outputFile)).Should().Be(TestFormatDispatcher.WrittenContent);
        logger.Warnings.Should().Equal(
            "Some source cells could not be processed as specified:",
            "Row 3, column \"age\": not recognized as a timestamp (\"twenty\")");
    }

    [Fact]
    public async Task RunAsync_WhenDispatcherSucceedsWithoutCellIssues_WritesNoWarnings()
    {
        // Arrange
        string inputFile = CreateTestFile("input.csv", TestCsvContent);
        string recipeFile = CreateTestFile("recipe.yaml", "name: Empty\nactions: []");
        string outputFile = Path.Combine(_testDir, "output.csv");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile };
        TestAppLogger logger = new();
        TestFormatDispatcher dispatcher = new();

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, dispatcher, new TempOutputPathProvider(), new TestStatusReporter());

        // Assert
        exitCode.Should().Be(ExitCode.Success);
        logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_WhenDispatcherSucceedsWithMoreCellIssues_WritesOverflowWarning()
    {
        // Arrange — the overflow flag comes from the dispatch result, so a dropped or
        // hard-coded HasMoreCellIssues in RunAsync must surface here.
        string inputFile = CreateTestFile("input.csv", TestCsvContent);
        string recipeFile = CreateTestFile("recipe.yaml", "name: Empty\nactions: []");
        string outputFile = Path.Combine(_testDir, "output.csv");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile };
        TestAppLogger logger = new();
        CellIssue[] issues = [.. Enumerable.Range(1, Issue.MaxReportedIssues).Select(rowNumber => new CellIssue($"Row {rowNumber}", "age", $"bad{rowNumber}", "not recognized as a timestamp"))];
        TestFormatDispatcher dispatcher = new(issues: issues, hasMoreCellIssues: true);

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, dispatcher, new TempOutputPathProvider(), new TestStatusReporter());

        // Assert — header, the capped entries in row order, then the closing indicator.
        exitCode.Should().Be(ExitCode.Success);
        logger.Warnings.Should().HaveCount(Issue.MaxReportedIssues + 2);
        logger.Warnings[0].Should().Be("Some source cells could not be processed as specified:");
        logger.Warnings[1].Should().Be("Row 1, column \"age\": not recognized as a timestamp (\"bad1\")");
        logger.Warnings[Issue.MaxReportedIssues].Should().Be(
            $"Row {Issue.MaxReportedIssues}, column \"age\": not recognized as a timestamp (\"bad{Issue.MaxReportedIssues}\")");
        logger.Warnings[^1].Should().Be(
            $"More than {Issue.MaxReportedIssues} source cells could not be processed; only the first {Issue.MaxReportedIssues} are listed.");
    }

    [Fact]
    public async Task RunAsync_WhenDispatcherSucceedsWithCellIssues_PublishesOutputBeforeWarning()
    {
        // Arrange — the logger probes the real output path from inside WriteWarningAsync,
        // so emitting warnings before the atomic publish would fail this test.
        string inputFile = CreateTestFile("input.csv", TestCsvContent);
        string recipeFile = CreateTestFile("recipe.yaml", "name: Empty\nactions: []");
        string outputFile = Path.Combine(_testDir, "output.csv");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile };
        OutputCheckingLogger logger = new(outputFile);
        TestFormatDispatcher dispatcher = new(
            issues: [new CellIssue("Row 3", "age", "twenty", "not recognized as a timestamp")]);

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, dispatcher, new TempOutputPathProvider(), new TestStatusReporter());

        // Assert
        exitCode.Should().Be(ExitCode.Success);
        logger.Warnings.Should().HaveCount(2);
        logger.OutputExistedForEveryWarning.Should().BeTrue();
    }

    [Fact]
    public async Task RunAsync_WhenDispatcherFailsWithCellIssues_WritesNoWarnings()
    {
        // Arrange — a failed run discards its output and reports its own error; cell-level
        // detail would only add noise on top of that.
        string inputFile = CreateTestFile("input.csv", TestCsvContent);
        string recipeFile = CreateTestFile("recipe.yaml", "name: Empty\nactions: []");
        string outputFile = Path.Combine(_testDir, "output.csv");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile };
        TestAppLogger logger = new();
        TestFormatDispatcher dispatcher = new(
            result: ExitCode.Failure,
            issues: [new CellIssue("Row 1", "age", "twenty", "not recognized as a timestamp")]);

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, dispatcher, new TempOutputPathProvider(), new TestStatusReporter());

        // Assert
        exitCode.Should().Be(ExitCode.Failure);
        logger.Warnings.Should().BeEmpty();
        File.Exists(outputFile).Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_CsvWithUnparseableTimestampCell_SucceedsAndWarnsForRowAndColumn()
    {
        // Arrange — end-to-end through the real pipeline: the bad cell passes through into
        // the output and is reported once, after the output is published.
        const string content = """
            date
            2024-03-15
            not-a-date
            """;
        const string recipeYaml = "name: Format date\nactions:\n  - type: FormatTimestamp\n    columnName: date\n    targetFormat: yyyy/MM/dd";
        string inputFile = CreateTestFile("input.csv", content);
        string recipeFile = CreateTestFile("recipe.yaml", recipeYaml);
        string outputFile = Path.Combine(_testDir, "output.csv");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile };
        TestAppLogger logger = new();

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, new GeneratedFormatDispatcher(), new TempOutputPathProvider(), new TestStatusReporter());

        // Assert
        exitCode.Should().Be(ExitCode.Success);
        string output = await File.ReadAllTextAsync(outputFile);
        output.Should().Contain("2024/03/15");
        output.Should().Contain("not-a-date");
        logger.Warnings.Should().HaveCount(2);
        logger.Warnings[0].Should().Be("Some source cells could not be processed as specified:");
        logger.Warnings[1].Should().StartWith("Row 2, column \"date\":");
        logger.Warnings[1].Should().Contain("not-a-date");
    }

    [Fact]
    public async Task RunAsync_JsonLinesWithBrokenLine_SucceedsAndSkipsIt()
    {
        // Arrange
        const string content = """
            {"date":"2024-03-15"}
            {"date": @@@}
            """;
        const string recipeYaml = "name: Format date\nactions:\n  - type: FormatTimestamp\n    columnName: date\n    targetFormat: yyyy/MM/dd";
        string inputFile = CreateTestFile("input.jsonl", content);
        string recipeFile = CreateTestFile("recipe.yaml", recipeYaml);
        string outputFile = Path.Combine(_testDir, "output.jsonl");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile };
        TestAppLogger logger = new();

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, new GeneratedFormatDispatcher(), new TempOutputPathProvider(), new TestStatusReporter());

        // Assert
        exitCode.Should().Be(ExitCode.Success);
        logger.Warnings.Should().Equal(
            "Some JSON Lines rows were skipped:",
            "Line 2: skipped because it is blank or not valid JSON",
            "Skipped 1 row in total.");
        string[] outputLines = await File.ReadAllLinesAsync(outputFile);
        outputLines.Should().Equal(["""{"date":"2024/03/15"}"""]);
    }

    [Fact]
    public async Task RunAsync_JsonLinesWithFillOnBrokenLine_SkipsTheLine()
    {
        // Arrange — Fill overwrites every output cell, but a broken line produces no output row.
        const string content = """
            {"date":"2024-03-15"}
            {"date": @@@}
            """;
        const string recipeYaml = "name: Fill date\nactions:\n  - type: Fill\n    columnName: date\n    value: N/A";
        string inputFile = CreateTestFile("input.jsonl", content);
        string recipeFile = CreateTestFile("recipe.yaml", recipeYaml);
        string outputFile = Path.Combine(_testDir, "output.jsonl");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile };
        TestAppLogger logger = new();

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, new GeneratedFormatDispatcher(), new TempOutputPathProvider(), new TestStatusReporter());

        // Assert
        exitCode.Should().Be(ExitCode.Success);
        logger.Warnings.Should().Equal(
            "Some JSON Lines rows were skipped:",
            "Line 2: skipped because it is blank or not valid JSON",
            "Skipped 1 row in total.");
        logger.Errors.Should().BeEmpty();
        string[] outputLines = await File.ReadAllLinesAsync(outputFile);
        outputLines.Should().Equal(["""{"date":"N/A"}"""]);
    }

    [Fact]
    public async Task RunAsync_JsonLinesWithDamageAfterTheFilteredColumn_SkipsTheLine()
    {
        // Arrange — the broken line's age matches the filter; only what follows it is damaged.
        const string content = """
            {"age":35,"other":1}
            {"age":40,"other":}
            {"age":20,"other":3}
            """;
        const string recipeYaml = "name: Filter age\nactions:\n  - type: Filter\n    columnName: age\n    operator: GreaterThan\n    comparisonType: Number\n    value: 30";
        string inputFile = CreateTestFile("input.jsonl", content);
        string recipeFile = CreateTestFile("recipe.yaml", recipeYaml);
        string outputFile = Path.Combine(_testDir, "output.jsonl");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile };
        TestAppLogger logger = new();

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, new GeneratedFormatDispatcher(), new TempOutputPathProvider(), new TestStatusReporter());

        // Assert
        exitCode.Should().Be(ExitCode.Success);
        logger.Warnings.Should().Equal(
            "Some JSON Lines rows were skipped:",
            "Line 2: skipped because it is blank or not valid JSON",
            "Skipped 1 row in total.");
        logger.Errors.Should().BeEmpty();
        string[] outputLines = await File.ReadAllLinesAsync(outputFile);
        outputLines.Should().Equal(["""{"age":35,"other":1}"""]);
    }

    [Theory]
    [InlineData("", "Line 2, column \"date\":")]
    [InlineData("\ndrillDownKeyPath:\n  - key: \"items\"", "Line 2, item 1, column \"date\":")]
    public async Task RunAsync_JsonLinesWithSkippedRowsAndBadCells_WarnsBothAndSucceeds(
        string drillDownSection, string expectedCellPrefix)
    {
        // Arrange — the same file feeds both read paths; Full Aggregation reads it twice.
        const string content = """

            {"date":"bad","items":[{"date":"bad"}]}
            {"date":
            """;
        string recipeYaml = "name: Format date\nactions:\n  - type: FormatTimestamp\n    columnName: date\n    targetFormat: yyyy/MM/dd"
            + drillDownSection;
        string inputFile = CreateTestFile("input.jsonl", content + "\n");
        string recipeFile = CreateTestFile("recipe.yaml", recipeYaml);
        string outputFile = Path.Combine(_testDir, "output.jsonl");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile };
        TestAppLogger logger = new();

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, new GeneratedFormatDispatcher(), new TempOutputPathProvider(), new TestStatusReporter());

        // Assert
        exitCode.Should().Be(ExitCode.Success);
        logger.Warnings.Should().HaveCount(6);
        logger.Warnings.Take(4).Should().Equal(
            "Some JSON Lines rows were skipped:",
            "Line 1: skipped because it is blank or not valid JSON",
            "Line 3: skipped because it is blank or not valid JSON",
            "Skipped 2 rows in total.");
        logger.Warnings[5].Should().StartWith(expectedCellPrefix);
    }

    /// <summary>
    /// Logger double that probes the real output path from inside <see cref="IAppLogger.WriteWarningAsync"/>,
    /// so a test can prove warnings are emitted only after the atomic publish has completed.
    /// </summary>
    private sealed class OutputCheckingLogger(string outputFile) : IAppLogger
    {
        public List<string> Warnings { get; } = [];

        public bool OutputExistedForEveryWarning { get; private set; } = true;

        public ValueTask WriteInfoAsync(string message) => ValueTask.CompletedTask;

        public ValueTask WriteWarningAsync(string message)
        {
            Warnings.Add(message);
            OutputExistedForEveryWarning &= File.Exists(outputFile);
            return ValueTask.CompletedTask;
        }

        public ValueTask WriteErrorAsync(string message) => ValueTask.CompletedTask;
    }
}

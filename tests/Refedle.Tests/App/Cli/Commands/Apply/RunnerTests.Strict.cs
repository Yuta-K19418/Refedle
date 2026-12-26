using AwesomeAssertions;
using Refedle.App;
using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.Parsing;

namespace Refedle.Tests.App.Cli.Commands.Apply;

// Strict runs: an issue fails the run, is reported, and nothing is published.
public sealed partial class RunnerTests
{
    private const string FormatDateRecipeYaml =
        "name: Format date\nactions:\n  - type: FormatTimestamp\n    columnName: date\n    targetFormat: yyyy/MM/dd";

    [Theory]
    [InlineData("csv")]
    [InlineData("jsonl")]
    [InlineData("json")]
    public async Task RunAsync_StrictWithBadCell_FailsReportsAndKeepsExistingOutput(string outputExtension)
    {
        // Arrange
        string inputFile = CreateTestFile("input.csv", "date\n2024-03-15\nnot-a-date\nalso-bad\n");
        string recipeFile = CreateTestFile("recipe.yaml", FormatDateRecipeYaml);
        string outputFile = CreateTestFile($"output.{outputExtension}", "existing");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile, IsStrict = true };
        TestAppLogger logger = new();

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, new GeneratedFormatDispatcher(), new TempOutputPathProvider(), new TestStatusReporter());

        // Assert
        exitCode.Should().Be(ExitCode.Failure);
        logger.Errors.Should().BeEmpty();
        logger.Warnings.Should().HaveCount(2);
        logger.Warnings[1].Should().StartWith("Row 2, column \"date\":");
        (await File.ReadAllTextAsync(outputFile)).Should().Be("existing");
        Directory.GetFiles(_testDir).Should().BeEquivalentTo([inputFile, recipeFile, outputFile]);
    }

    [Theory]
    [InlineData("{\"date\":\"2024-03-15\"}\n{broken\n{\"date\":\"2024-03-16\"}\n", "", "Line 2:")]
    [InlineData("{\"date\":\"2024-03-15\"}\n[1]\n", "", "Line 2:")]
    [InlineData("{\"date\":\"2024-03-15\"}\n\n", "", "Line 2:")]
    [InlineData("{broken\n", "", "Line 1:")]
    [InlineData("{\"items\":[{\"date\":\"2024-03-15\"}]}\n{broken\n", "\ndrillDownKeyPath:\n  - key: \"items\"", "Line 2:")]
    [InlineData("{broken\n{\"items\":[{\"date\":\"2024-03-15\"}]}\n", "\ndrillDownKeyPath:\n  - key: \"items\"", "Line 1:")]
    public async Task RunAsync_StrictWithSkippedJsonLine_FailsReportsAndWritesNoOutput(
        string content, string drillDownSection, string expectedEntryPrefix)
    {
        // Arrange
        string inputFile = CreateTestFile("input.jsonl", content);
        string recipeFile = CreateTestFile("recipe.yaml", "name: Empty\nactions: []" + drillDownSection);
        string outputFile = Path.Combine(_testDir, "output.jsonl");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile, IsStrict = true };
        TestAppLogger logger = new();

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, new GeneratedFormatDispatcher(), new TempOutputPathProvider(), new TestStatusReporter());

        // Assert
        exitCode.Should().Be(ExitCode.Failure);
        logger.Errors.Should().BeEmpty();
        logger.Warnings.Should().HaveCount(3);
        logger.Warnings[1].Should().StartWith(expectedEntryPrefix);
        Directory.GetFiles(_testDir).Should().BeEquivalentTo([inputFile, recipeFile]);
    }

    [Fact]
    public async Task RunAsync_StrictWithoutIssues_PublishesOutput()
    {
        // Arrange
        string inputFile = CreateTestFile("input.csv", "date\n2024-03-15\n");
        string recipeFile = CreateTestFile("recipe.yaml", FormatDateRecipeYaml);
        string outputFile = Path.Combine(_testDir, "output.csv");
        Arguments args = new() { InputFile = inputFile, RecipeFile = recipeFile, OutputFile = outputFile, IsStrict = true };
        TestAppLogger logger = new();

        // Act
        ExitCode exitCode = await Runner.RunAsync(args, logger, new GeneratedFormatDispatcher(), new TempOutputPathProvider(), new TestStatusReporter());

        // Assert
        exitCode.Should().Be(ExitCode.Success);
        logger.Warnings.Should().BeEmpty();
        (await File.ReadAllLinesAsync(outputFile)).Should().Equal("date", "2024/03/15");
    }
}

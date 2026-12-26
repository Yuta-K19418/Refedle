using AwesomeAssertions;
using Refedle.E2ETests.Helpers;

namespace Refedle.E2ETests.Cli;

public sealed class StrictTests
{
    [Fact]
    public async Task Apply_JsonLinesToJsonLines_WithStrictAndNoIssues_ExitsWithZeroAndWritesEveryRecord()
    {
        // Arrange
        using TestDirectory testDirectory = new();
        string jsonLinesContent = """
            {"name":"Alice","age":30}
            {"name":"Bob","age":25}
            """;
        string inputFile = testDirectory.CreateFile("input.jsonl", jsonLinesContent);
        string recipeFile = testDirectory.CreateFile("recipe.yaml", "name: Empty\nactions: []");
        string outputFile = Path.Combine(testDirectory.Path, "output.jsonl");

        // Act
        CliProcessResult result = await CliProcess.RunWithArgumentsAsync(
            ["apply", "--input", inputFile, "--recipe", recipeFile, "--output", outputFile, "--strict"]);

        // Assert
        result.ExitCode.Should().Be(0);
        result.StandardError.Should().BeEmpty();
        File.Exists(outputFile).Should().BeTrue();
        IReadOnlyList<string> lines = await OutputFile.ReadLinesAsync(outputFile);
        lines.Should().Equal(
            """{"name":"Alice","age":30}""",
            """{"name":"Bob","age":25}""");
    }
}

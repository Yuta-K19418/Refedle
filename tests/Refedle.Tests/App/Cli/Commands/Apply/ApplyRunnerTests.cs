using AwesomeAssertions;
using Refedle.App;
using Refedle.App.Cli.Commands.Apply;
using Refedle.TestHelpers.IO;

namespace Refedle.Tests.App.Cli.Commands.Apply;

public sealed class ApplyRunnerTests
{
    [Fact]
    public async Task RunAsync_WithStrictAndDryRun_RunsTheDryRunOnly()
    {
        // Arrange — the broken line would fail a strict run, but a dry run converts no data.
        using TempFile inputFile = TempFile.ReservePath(".jsonl");
        using TempFile recipeFile = TempFile.ReservePath(".yaml");
        await File.WriteAllTextAsync(inputFile.Path, "{\"a\":1}\n{broken\n");
        await File.WriteAllTextAsync(recipeFile.Path, "name: Empty\nactions: []");
        TestAppLogger logger = new();

        // Act
        ExitCode exitCode = await ApplyRunner.RunAsync(
            ["--input", inputFile.Path, "--recipe", recipeFile.Path, "--strict", "--dry-run"],
            logger,
            new TestStatusReporter(),
            CancellationToken.None);

        // Assert
        exitCode.Should().Be(ExitCode.Success);
        logger.Errors.Should().BeEmpty();
        logger.Warnings.Should().BeEmpty();
    }
}

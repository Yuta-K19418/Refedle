using AwesomeAssertions;
using Refedle.App;
using Refedle.App.Cli.Commands.Help;

namespace Refedle.Tests.App.Cli.Commands.Help;

public sealed class HelpCommandTests
{
    [Theory]
    [InlineData(true, "--help")]
    [InlineData(true, "-h")]
    [InlineData(true, "help")]
    [InlineData(true, "help", "ignored")]
    [InlineData(true, "apply", "--help")]
    [InlineData(true, "apply", "-h")]
    [InlineData(false, "apply", "help")]
    [InlineData(false, "input.csv", "help")]
    [InlineData(false)]
    public void IsMatch_WithArguments_ReturnsExpectedDispatchDecision(bool expected, params string[] arguments)
    {
        // Arrange

        // Act
        bool isMatch = HelpCommand.IsMatch(arguments);

        // Assert
        isMatch.Should().Be(expected);
    }

    [Theory]
    [InlineData("Usage:")]
    [InlineData("Commands:")]
    [InlineData("apply options:")]
    [InlineData("Options:")]
    [InlineData("apply")]
    [InlineData("update")]
    [InlineData("version")]
    [InlineData("help")]
    [InlineData("--input <path>")]
    [InlineData("--recipe <path>")]
    [InlineData("--output <path>")]
    [InlineData("--dry-run")]
    [InlineData("--strict")]
    [InlineData("--file <path>")]
    [InlineData("--version")]
    [InlineData("--help, -h")]
    public async Task RunAsync_WithAnyState_WritesAllHelpSectionsAndEntriesAndReturnsSuccess(string expectedFragment)
    {
        // Arrange
        TestAppLogger logger = new();
        HelpCommand command = new(logger);

        // Act
        ExitCode exitCode = await command.RunAsync();

        // Assert
        exitCode.Should().Be(ExitCode.Success);
        logger.Infos.Should().ContainSingle().Which.Should().Contain(expectedFragment);
        logger.Warnings.Should().BeEmpty();
        logger.Errors.Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_WithAnyState_WritesApplyOptionsSectionAsAContiguousBlock()
    {
        // Arrange — a contiguous block proves the five options belong to the 'apply options:'
        // section rather than each line floating anywhere in the help text.
        const string expectedSection = """
            apply options:
              --input <path>     Input data file (CSV / JSON / JSON Lines)
              --recipe <path>    Recipe YAML to apply
              --output <path>    Output file (optional with --dry-run)
              --dry-run          Validate and print the resolved plan without writing output
              --strict           Fail on the first data issue and write no output
            """;
        TestAppLogger logger = new();
        HelpCommand command = new(logger);

        // Act
        ExitCode exitCode = await command.RunAsync();

        // Assert
        exitCode.Should().Be(ExitCode.Success);
        logger.Infos.Should().ContainSingle().Which.Should().Contain(expectedSection);
    }
}

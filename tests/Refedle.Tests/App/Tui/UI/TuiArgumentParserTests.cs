using AwesomeAssertions;
using Refedle.App.Tui.UI;
using Refedle.Engine;

namespace Refedle.Tests.App.Tui.UI;

public sealed class TuiArgumentParserTests
{
    [Fact]
    public void Parse_NoArgs_ReturnsBothNull()
    {
        // Arrange
        string[] args = [];

        // Act
        Result<TuiStartupOptions> result = TuiArgumentParser.Parse(args);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.InputFile.Should().BeNull();
        result.Value.RecipeFile.Should().BeNull();
    }

    [Fact]
    public void Parse_FileFlag_SetsInputFile()
    {
        // Arrange
        string[] args = ["--file", "path.csv"];

        // Act
        Result<TuiStartupOptions> result = TuiArgumentParser.Parse(args);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.InputFile.Should().Be("path.csv");
        result.Value.RecipeFile.Should().BeNull();
    }

    [Fact]
    public void Parse_RecipeFlag_SetsRecipeFile()
    {
        // Arrange
        string[] args = ["--recipe", "recipe.yaml"];

        // Act
        Result<TuiStartupOptions> result = TuiArgumentParser.Parse(args);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.InputFile.Should().BeNull();
        result.Value.RecipeFile.Should().Be("recipe.yaml");
    }

    [Fact]
    public void Parse_BothFlags_SetsBothProperties()
    {
        // Arrange
        string[] args = ["--file", "path.csv", "--recipe", "recipe.yaml"];

        // Act
        Result<TuiStartupOptions> result = TuiArgumentParser.Parse(args);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.InputFile.Should().Be("path.csv");
        result.Value.RecipeFile.Should().Be("recipe.yaml");
    }

    [Theory]
    [InlineData(new[] { "--file", "a.csv", "--file", "b" }, "--file")]
    [InlineData(new[] { "--file", "a.csv", "--file" }, "--file")]
    [InlineData(new[] { "--file", "a.csv", "--file", "--recipe", "c" }, "--file")]
    [InlineData(new[] { "--recipe", "a.yaml", "--recipe", "b" }, "--recipe")]
    [InlineData(new[] { "--recipe", "a.yaml", "--recipe" }, "--recipe")]
    [InlineData(new[] { "--recipe", "a.yaml", "--recipe", "--file", "c" }, "--recipe")]
    public void Parse_DuplicateFlag_ReportsSpecifiedMoreThanOnce(string[] args, string flag)
    {
        // Arrange: the input and expected values come from InlineData.

        // Act
        Result<TuiStartupOptions> result = TuiArgumentParser.Parse(args);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be($"{flag} specified more than once.");
    }

    [Theory]
    [InlineData(new[] { "--file" }, "--file")]
    [InlineData(new[] { "--file", "--recipe", "c" }, "--file")]
    [InlineData(new[] { "--file", "--unknown" }, "--file")]
    [InlineData(new[] { "--recipe" }, "--recipe")]
    [InlineData(new[] { "--recipe", "--file", "c" }, "--recipe")]
    [InlineData(new[] { "--recipe", "--unknown" }, "--recipe")]
    public void Parse_FlagWithoutValue_ReportsRequiresValue(string[] args, string flag)
    {
        // Arrange: the input and expected values come from InlineData.

        // Act
        Result<TuiStartupOptions> result = TuiArgumentParser.Parse(args);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be($"{flag} requires a value.");
    }

    [Theory]
    [InlineData(new[] { "--unknown" }, "--unknown")]
    [InlineData(new[] { "--file", "a.csv", "--unknown" }, "--unknown")]
    [InlineData(new[] { "--recipe", "a.yaml", "--unknown" }, "--unknown")]
    [InlineData(new[] { "--unknown", "--file" }, "--unknown")]
    [InlineData(new[] { "--" }, "--")]
    public void Parse_UnknownOption_ReportsUnknownOption(string[] args, string option)
    {
        // Arrange: the input and expected values come from InlineData.

        // Act
        Result<TuiStartupOptions> result = TuiArgumentParser.Parse(args);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be($"Unknown option: {option}");
    }

    [Fact]
    public void Parse_RecipeBeforeFile_SetsCorrectly()
    {
        // Arrange
        string[] args = ["--recipe", "recipe.yaml", "--file", "path.csv"];

        // Act
        Result<TuiStartupOptions> result = TuiArgumentParser.Parse(args);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.InputFile.Should().Be("path.csv");
        result.Value.RecipeFile.Should().Be("recipe.yaml");
    }

    [Fact]
    public void Parse_FilePathWithSpaces_SetsCorrectPath()
    {
        // Arrange
        string[] args = ["--file", "my file.csv"];

        // Act
        Result<TuiStartupOptions> result = TuiArgumentParser.Parse(args);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.InputFile.Should().Be("my file.csv");
        result.Value.RecipeFile.Should().BeNull();
    }

    [Fact]
    public void Parse_NonFlagArgument_IsIgnored()
    {
        // Arrange
        string[] args = ["stray", "--file", "path.csv"];

        // Act
        Result<TuiStartupOptions> result = TuiArgumentParser.Parse(args);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.InputFile.Should().Be("path.csv");
        result.Value.RecipeFile.Should().BeNull();
    }
}

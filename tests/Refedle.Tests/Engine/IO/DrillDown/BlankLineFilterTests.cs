using System.Text;
using AwesomeAssertions;
using Refedle.Engine.IO.DrillDown;

namespace Refedle.Tests.Engine.IO.DrillDown;

public sealed class BlankLineFilterTests
{
    [Fact]
    public void SkipBlankLines_NullLines_ThrowsArgumentNullException()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = null!;

        // Act
        Action act = () => BlankLineFilter.SkipBlankLines(lines);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void SkipBlankLines_EmptySequence_ReturnsEmpty()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = [];

        // Act
        IEnumerable<JsonRawBytes> result = BlankLineFilter.SkipBlankLines(lines);

        // Assert
        result.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\r")]
    [InlineData("\n")]
    [InlineData(" \t\r\n")]
    public void SkipBlankLines_WhitespaceOnlyLine_ReturnsEmpty(string line)
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = [ToRawBytes(line)];

        // Act
        IEnumerable<JsonRawBytes> result = BlankLineFilter.SkipBlankLines(lines);

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void SkipBlankLines_ValidLines_ReturnsAllInOrder()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = [ToRawBytes("{\"a\":1}"), ToRawBytes("{\"b\":2}")];

        // Act
        IEnumerable<string> result = BlankLineFilter.SkipBlankLines(lines).Select(ToText);

        // Assert
        result.Should().Equal("{\"a\":1}", "{\"b\":2}");
    }

    [Fact]
    public void SkipBlankLines_BlankLinesBetweenValidLines_ReturnsOnlyValidLinesInOrder()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines =
        [
            ToRawBytes("{\"a\":1}"),
            ToRawBytes(""),
            ToRawBytes("   "),
            ToRawBytes("\t"),
            ToRawBytes("{\"b\":2}"),
        ];

        // Act
        IEnumerable<string> result = BlankLineFilter.SkipBlankLines(lines).Select(ToText);

        // Assert
        result.Should().Equal("{\"a\":1}", "{\"b\":2}");
    }

    [Fact]
    public void SkipBlankLines_LineWithLeadingAndTrailingWhitespaceAroundJson_IsKept()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = [ToRawBytes("  {\"a\":1} ")];

        // Act
        IEnumerable<string> result = BlankLineFilter.SkipBlankLines(lines).Select(ToText);

        // Assert
        result.Should().Equal("  {\"a\":1} ");
    }

    [Fact]
    public void SkipBlankLines_NonAsciiWhitespaceOnlyLine_IsKept()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = [ToRawBytes("\u3000")];

        // Act
        IEnumerable<string> result = BlankLineFilter.SkipBlankLines(lines).Select(ToText);

        // Assert
        result.Should().Equal("\u3000");
    }

    [Fact]
    public void SkipBlankLines_ThrowingSource_DefersEnumeration()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = Enumerable.Range(0, 1)
            .Select(static _ => ThrowWhileEnumerating());

        // Act
        IEnumerable<JsonRawBytes> result = BlankLineFilter.SkipBlankLines(lines);
        Func<JsonRawBytes[]> enumerate = () => [.. result];

        // Assert
        enumerate.Should().Throw<InvalidOperationException>();
    }

    private static JsonRawBytes ToRawBytes(string value) => new(Encoding.UTF8.GetBytes(value));

    private static string ToText(JsonRawBytes value) => Encoding.UTF8.GetString(value.Span);

    private static JsonRawBytes ThrowWhileEnumerating() => throw new InvalidOperationException();
}

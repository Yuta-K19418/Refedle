using System.Text;
using AwesomeAssertions;
using Refedle.Engine.IO.JsonLines;

namespace Refedle.Tests.Engine.IO.JsonLines;

public sealed class JsonLineValidatorTests
{
    [Theory]
    [InlineData("""{"a":1}""", true)]
    [InlineData("""{"a":1} """, true)]
    [InlineData("{\"a\":1}\r", true)]
    [InlineData("""{"a":1} garbage""", false)]
    [InlineData("""{"a":1}{"b":2}""", false)]
    [InlineData("""{"a":1,"b":""", false)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData("\t", false)]
    [InlineData("[1,2]", false)]
    [InlineData("12", false)]
    [InlineData("\"x\"", false)]
    [InlineData("null", false)]
    [InlineData("true", false)]
    [InlineData("12 34", false)]
    [InlineData("[1,2", false)]
    public void IsSingleJsonObject_ByLineKind_ReturnsExpected(string line, bool expected)
    {
        // Arrange
        ReadOnlySpan<byte> bytes = Encoding.UTF8.GetBytes(line);

        // Act
        bool result = JsonLineValidator.IsSingleJsonObject(bytes);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("""{"a":1}""", true)]
    [InlineData("""{"a":1} """, true)]
    [InlineData("{\"a\":1}\r", true)]
    [InlineData("""{"a":1} garbage""", false)]
    [InlineData("""{"a":1}{"b":2}""", false)]
    [InlineData("""{"a":1,"b":""", false)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData("\t", false)]
    [InlineData("[1,2]", true)]
    [InlineData("12", true)]
    [InlineData("\"x\"", true)]
    [InlineData("null", true)]
    [InlineData("true", true)]
    [InlineData("12 34", false)]
    [InlineData("[1,2", false)]
    public void IsSingleJsonValue_ByLineKind_ReturnsExpected(string line, bool expected)
    {
        // Arrange
        ReadOnlySpan<byte> bytes = Encoding.UTF8.GetBytes(line);

        // Act
        bool result = JsonLineValidator.IsSingleJsonValue(bytes);

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void IsSingleJsonObject_WithInvalidUtf8InStringValue_ReturnsFalse()
    {
        // Arrange — 0xFF never occurs in UTF-8
        ReadOnlySpan<byte> line = [.. "{\"b\":\""u8, 0xFF, .. "\"}"u8];

        // Act
        bool result = JsonLineValidator.IsSingleJsonObject(line);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsSingleJsonValue_WithInvalidUtf8InStringValue_ReturnsFalse()
    {
        // Arrange — 0xFF never occurs in UTF-8
        ReadOnlySpan<byte> line = [.. "{\"b\":\""u8, 0xFF, .. "\"}"u8];

        // Act
        bool result = JsonLineValidator.IsSingleJsonValue(line);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsSingleJsonObject_WithInvalidUtf8InKey_ReturnsFalse()
    {
        // Arrange — 0xFF never occurs in UTF-8
        ReadOnlySpan<byte> line = [.. "{\"b"u8, 0xFF, .. "\":1}"u8];

        // Act
        bool result = JsonLineValidator.IsSingleJsonObject(line);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsSingleJsonValue_WithInvalidUtf8InKey_ReturnsFalse()
    {
        // Arrange — 0xFF never occurs in UTF-8
        ReadOnlySpan<byte> line = [.. "{\"b"u8, 0xFF, .. "\":1}"u8];

        // Act
        bool result = JsonLineValidator.IsSingleJsonValue(line);

        // Assert
        result.Should().BeFalse();
    }
}

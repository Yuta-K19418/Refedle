using System.Text;
using AwesomeAssertions;
using Refedle.Engine.IO;

namespace Refedle.Tests.Engine.IO;

public sealed class NumericParserTests
{
    [Theory]
    [InlineData("123", 123L)]
    [InlineData("-123", -123L)]
    [InlineData("+7", 7L)]
    [InlineData("0", 0L)]
    [InlineData("-0", 0L)]
    [InlineData(" 789 ", 789L)]
    [InlineData("\t789\t", 789L)]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("-9223372036854775808", long.MinValue)]
    public void TryParseWholeNumber_Chars_ValidValues_ReturnsTrue(string input, long expected)
    {
        // Arrange
        ReadOnlySpan<char> value = input.AsSpan();

        // Act
        bool success = NumericParser.TryParseWholeNumber(value, out long result);

        // Assert
        success.Should().BeTrue();
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("12.34")]
    [InlineData("1,000")]
    [InlineData("1.5e10")]
    [InlineData("12abc")]
    [InlineData("9223372036854775808")]
    [InlineData("-9223372036854775809")]
    [InlineData("　123")]
    [InlineData("123　")]
    [InlineData(" 123")]
    [InlineData("123 ")]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParseWholeNumber_Chars_InvalidValues_ReturnsFalse(string input)
    {
        // Arrange
        ReadOnlySpan<char> value = input.AsSpan();

        // Act
        bool success = NumericParser.TryParseWholeNumber(value, out _);

        // Assert
        success.Should().BeFalse();
    }

    [Theory]
    [InlineData("12.34", 12.34)]
    [InlineData("1,002.34", 1002.34)]
    [InlineData("-0.5", -0.5)]
    [InlineData("123", 123.0)]
    [InlineData("1.5e10", 1.5e10)]
    [InlineData("-2.3E-5", -2.3e-5)]
    [InlineData(" 3.14 ", 3.14)]
    public void TryParseFloatingPoint_Chars_ValidValues_ReturnsTrue(string input, double expected)
    {
        // Arrange
        ReadOnlySpan<char> value = input.AsSpan();

        // Act
        bool success = NumericParser.TryParseFloatingPoint(value, out double result);

        // Assert
        success.Should().BeTrue();
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("12.34abc")]
    [InlineData("abc")]
    [InlineData("　" + "3.14")]
    [InlineData("3.14　")]
    [InlineData(" " + "3.14")]
    [InlineData("3.14 ")]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParseFloatingPoint_Chars_InvalidValues_ReturnsFalse(string input)
    {
        // Arrange
        ReadOnlySpan<char> value = input.AsSpan();

        // Act
        bool success = NumericParser.TryParseFloatingPoint(value, out _);

        // Assert
        success.Should().BeFalse();
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    public void TryParseFloatingPoint_Chars_SpecialValues_ReturnsTrue(string input)
    {
        // Arrange
        ReadOnlySpan<char> value = input.AsSpan();

        // Act
        bool success = NumericParser.TryParseFloatingPoint(value, out _);

        // Assert
        success.Should().BeTrue();
    }

    [Theory]
    [InlineData("42", true)]
    [InlineData("3.14", true)]
    [InlineData("1,000", true)]
    [InlineData("9223372036854775808", true)]
    [InlineData(" 42 ", true)]
    [InlineData("abc", false)]
    [InlineData(" 42", false)]
    [InlineData("", false)]
    public void IsNumeric_ValueScenarios_ReturnsExpected(string input, bool expected)
    {
        // Arrange
        ReadOnlySpan<char> value = input.AsSpan();

        // Act
        bool result = NumericParser.IsNumeric(value);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("123", 123L)]
    [InlineData("-123", -123L)]
    [InlineData("0", 0L)]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("-9223372036854775808", long.MinValue)]
    public void TryParseWholeNumber_Utf8_ValidValues_ReturnsTrue(string input, long expected)
    {
        // Arrange
        byte[] bytes = Encoding.UTF8.GetBytes(input);

        // Act
        bool success = NumericParser.TryParseWholeNumber(bytes, out long result);

        // Assert
        success.Should().BeTrue();
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("1e5")]
    [InlineData("123abc")]
    [InlineData("9223372036854775808")]
    [InlineData(" 1")]
    [InlineData("")]
    public void TryParseWholeNumber_Utf8_InvalidValues_ReturnsFalse(string input)
    {
        // Arrange
        byte[] bytes = Encoding.UTF8.GetBytes(input);

        // Act
        bool success = NumericParser.TryParseWholeNumber(bytes, out _);

        // Assert
        success.Should().BeFalse();
    }

    [Theory]
    [InlineData("3.14", 3.14)]
    [InlineData("-0.5", -0.5)]
    [InlineData("1e5", 1e5)]
    [InlineData("1.5E-3", 1.5e-3)]
    [InlineData("42", 42.0)]
    [InlineData("9223372036854775808", 9223372036854775808.0)]
    [InlineData("1e999", double.PositiveInfinity)]
    public void TryParseFloatingPoint_Utf8_ValidValues_ReturnsTrue(string input, double expected)
    {
        // Arrange
        byte[] bytes = Encoding.UTF8.GetBytes(input);

        // Act
        bool success = NumericParser.TryParseFloatingPoint(bytes, out double result);

        // Assert
        success.Should().BeTrue();
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("1.5abc")]
    [InlineData("abc")]
    [InlineData("1.5 ")]
    [InlineData("1,000.5")]
    [InlineData("")]
    public void TryParseFloatingPoint_Utf8_InvalidValues_ReturnsFalse(string input)
    {
        // Arrange
        byte[] bytes = Encoding.UTF8.GetBytes(input);

        // Act
        bool success = NumericParser.TryParseFloatingPoint(bytes, out _);

        // Assert
        success.Should().BeFalse();
    }
}

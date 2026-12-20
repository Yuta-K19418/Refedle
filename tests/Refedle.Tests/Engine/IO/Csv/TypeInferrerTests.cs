using AwesomeAssertions;
using Refedle.Engine.IO.Csv;
using Refedle.Engine.Types;

namespace Refedle.Tests.Engine.IO.Csv;

public sealed class TypeInferrerTests
{
    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("True", true)]
    [InlineData("  true  ", true)]
    [InlineData("false", false)]
    [InlineData("FALSE", false)]
    [InlineData("False", false)]
    [InlineData("  false  ", false)]
    public void TryParseBoolean_ValidValues_ReturnsTrue(string input, bool expected)
    {
        // Arrange

        // Act
        bool parsed = TypeInferrer.TryParseBoolean(input.AsSpan(), out bool result);

        // Assert
        parsed.Should().BeTrue();
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("truee")]
    [InlineData("tru")]
    [InlineData("fals")]
    [InlineData("yes")]
    [InlineData("no")]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParseBoolean_InvalidValues_ReturnsFalse(string input)
    {
        // Arrange

        // Act
        bool parsed = TypeInferrer.TryParseBoolean(input.AsSpan(), out _);

        // Assert
        parsed.Should().BeFalse();
    }

    [Theory]
    [InlineData("2024-01-15", 2024, 1, 15, 0, 0, 0, DateTimeKind.Unspecified)]
    [InlineData("2024-01-15T10:30:00", 2024, 1, 15, 10, 30, 0, DateTimeKind.Unspecified)]
    [InlineData("2024-01-15T10:30:00Z", 2024, 1, 15, 10, 30, 0, DateTimeKind.Utc)]
    [InlineData("  2024-01-15  ", 2024, 1, 15, 0, 0, 0, DateTimeKind.Unspecified)]
    public void TryParseTimestamp_ValidValues_ReturnsTrue(
        string input,
        int year,
        int month,
        int day,
        int hour,
        int minute,
        int second,
        DateTimeKind kind
    )
    {
        // Arrange
        DateTime expected = new(year, month, day, hour, minute, second, kind);

        // Act
        bool parsed = TypeInferrer.TryParseTimestamp(input.AsSpan(), out DateTimeOffset result);

        // Assert
        parsed.Should().BeTrue();
        result.Date.Should().Be(expected.Date);
    }

    [Theory]
    [InlineData("invalid-date")]
    [InlineData("2024-13-45")]
    [InlineData("not-a-date")]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParseTimestamp_InvalidValues_ReturnsFalse(string input)
    {
        // Arrange

        // Act
        bool parsed = TypeInferrer.TryParseTimestamp(input.AsSpan(), out _);

        // Assert
        parsed.Should().BeFalse();
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("\t\n\r ", true)]
    [InlineData("text", false)]
    [InlineData("  text  ", false)]
    [InlineData("123", false)]
    public void IsEmptyOrWhitespace_DetectsCorrectly(string input, bool expected)
    {
        // Arrange

        // Act
        bool result = TypeInferrer.IsEmptyOrWhitespace(input.AsSpan());

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("true", ColumnType.Boolean)]
    [InlineData("false", ColumnType.Boolean)]
    [InlineData("TRUE", ColumnType.Boolean)]
    [InlineData("\u00A0true", ColumnType.Boolean)]
    [InlineData("true\u00A0", ColumnType.Boolean)]
    [InlineData("\u3000true", ColumnType.Boolean)]
    [InlineData("true\u3000", ColumnType.Boolean)]
    public void InferType_PrioritizesBoolean(string input, ColumnType expected)
    {
        // Arrange

        // Act
        ColumnType result = TypeInferrer.InferType(input.AsSpan());

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("123", ColumnType.WholeNumber)]
    [InlineData("-456", ColumnType.WholeNumber)]
    [InlineData("0", ColumnType.WholeNumber)]
    public void InferType_PrioritizesWholeNumberOverFloatingPoint(string input, ColumnType expected)
    {
        // Arrange

        // Act
        ColumnType result = TypeInferrer.InferType(input.AsSpan());

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("12.34", ColumnType.FloatingPoint)]
    [InlineData("1,002.34", ColumnType.FloatingPoint)]
    [InlineData("-0.5", ColumnType.FloatingPoint)]
    [InlineData("1.5e10", ColumnType.FloatingPoint)]
    [InlineData("NaN", ColumnType.FloatingPoint)]
    public void InferType_DetectsFloatingPoint(string input, ColumnType expected)
    {
        // Arrange

        // Act
        ColumnType result = TypeInferrer.InferType(input.AsSpan());

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("2024-01-15", ColumnType.Timestamp)]
    [InlineData("2024-01-15T10:30:00", ColumnType.Timestamp)]
    [InlineData("1/15/2024", ColumnType.Timestamp)]
    public void InferType_DetectsTimestamp(string input, ColumnType expected)
    {
        // Arrange

        // Act
        ColumnType result = TypeInferrer.InferType(input.AsSpan());

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("hello world", ColumnType.Text)]
    [InlineData("abc123def", ColumnType.Text)]
    [InlineData("12.34.56", ColumnType.Text)]
    [InlineData("not-a-date-or-number", ColumnType.Text)]
    [InlineData("", ColumnType.Text)]
    [InlineData("   ", ColumnType.Text)]
    public void InferType_FallbackToText(string input, ColumnType expected)
    {
        // Arrange

        // Act
        ColumnType result = TypeInferrer.InferType(input.AsSpan());

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(" 123 ", ColumnType.WholeNumber)]
    [InlineData(" 3.14 ", ColumnType.FloatingPoint)]
    [InlineData("\u3000123", ColumnType.Text)]
    [InlineData("123\u3000", ColumnType.Text)]
    [InlineData("\u00A0123", ColumnType.Text)]
    [InlineData("123\u00A0", ColumnType.Text)]
    [InlineData("\u3000" + "3.75", ColumnType.Text)]
    [InlineData("3.75\u00A0", ColumnType.Text)]
    [InlineData("\u00A0" + "3.75", ColumnType.Text)]
    [InlineData("3.75\u3000", ColumnType.Text)]
    [InlineData("\u00A0" + "3.75\u3000", ColumnType.Text)]
    [InlineData("\u3000" + "3.75\u00A0", ColumnType.Text)]
    [InlineData("\u00A0123\u3000", ColumnType.Text)]
    public void InferType_NumberWithSurroundingWhitespace_FollowsNumericParser(string input, ColumnType expected)
    {
        // Arrange
        ReadOnlySpan<char> value = input.AsSpan();

        // Act
        ColumnType result = TypeInferrer.InferType(value);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(" true ")]
    [InlineData("\ttrue\t")]
    [InlineData("\u00A0true")]
    [InlineData("true\u00A0")]
    [InlineData("\u3000true")]
    [InlineData("true\u3000")]
    public void TryParseBoolean_SurroundingUnicodeWhitespace_ReturnsTrue(string input)
    {
        // Arrange
        ReadOnlySpan<char> value = input.AsSpan();

        // Act
        bool success = TypeInferrer.TryParseBoolean(value, out bool result);

        // Assert
        success.Should().BeTrue();
        result.Should().BeTrue();
    }

    [Theory]
    [InlineData(" 2024-01-15 ")]
    [InlineData("\t2024-01-15\t")]
    [InlineData("\u00A0" + "2024-01-15")]
    [InlineData("2024-01-15\u00A0")]
    [InlineData("\u3000" + "2024-01-15")]
    [InlineData("2024-01-15\u3000")]
    public void TryParseTimestamp_SurroundingUnicodeWhitespace_ReturnsTrue(string input)
    {
        // Arrange
        ReadOnlySpan<char> value = input.AsSpan();

        // Act
        bool success = TypeInferrer.TryParseTimestamp(value, out DateTimeOffset result);

        // Assert
        success.Should().BeTrue();
        result.Should().Be(new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("0001-01-01T00:00:00+09:00")]
    [InlineData("9999-12-31T23:00:00-05:00")]
    public void TryParseTimestamp_OutOfRangeAfterUtcConversion_ReturnsFalse(string input)
    {
        // Arrange
        ReadOnlySpan<char> value = input.AsSpan();

        // Act
        bool success = TypeInferrer.TryParseTimestamp(value, out _);

        // Assert
        success.Should().BeFalse();
    }

    [Fact]
    public void TryParseTimestamp_OffsetValue_KeepsOffset()
    {
        // Arrange
        ReadOnlySpan<char> value = "2026-01-01T00:00:01+09:00".AsSpan();

        // Act
        bool success = TypeInferrer.TryParseTimestamp(value, out DateTimeOffset result);

        // Assert
        success.Should().BeTrue();
        result.Offset.Should().Be(TimeSpan.FromHours(9));
    }

    [Theory]
    [InlineData("\u00A0" + "3.14")]
    [InlineData("3.14\u00A0")]
    [InlineData("\u3000" + "3.14")]
    [InlineData("3.14\u3000")]
    [InlineData("\u00A0" + "3.14\u3000")]
    public void InferType_DecimalLookingDateWithUnicodeWhitespace_ReturnsTimestamp(string input)
    {
        // Arrange
        ReadOnlySpan<char> value = input.AsSpan();

        // Act
        ColumnType result = TypeInferrer.InferType(value);

        // Assert
        result.Should().Be(ColumnType.Timestamp);
    }
}

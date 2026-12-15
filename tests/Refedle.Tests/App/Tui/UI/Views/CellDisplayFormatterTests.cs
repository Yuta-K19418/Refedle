using AwesomeAssertions;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine.Types;

namespace Refedle.Tests.App.Tui.UI.Views;

public sealed class CellDisplayFormatterTests
{
    [Theory]
    [InlineData("007", ColumnType.Text)]
    [InlineData("{\"a\":1}", ColumnType.JsonObject)]
    [InlineData("[1,2]", ColumnType.JsonArray)]
    public void FormatCellValue_WithNonNumericTypes_ReturnsRawValue(string rawValue, ColumnType type)
    {
        // Arrange — the raw value and column type are the complete input

        // Act
        string result = CellDisplayFormatter.FormatCellValue(rawValue, type, formatString: null);

        // Assert
        result.Should().Be(rawValue);
    }

    [Theory]
    [InlineData("TRUE", "true")]
    [InlineData("FALSE", "false")]
    public void FormatCellValue_WithBooleanCast_ReturnsCanonicalLowercase(string rawValue, string expected)
    {
        // Arrange — the raw value and column type are the complete input

        // Act
        string result = CellDisplayFormatter.FormatCellValue(rawValue, ColumnType.Boolean, formatString: null);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(null, "2024-03-20 14:05:33")]
    [InlineData("", "2024-03-20 14:05:33")]
    [InlineData("yyyy/MM/dd", "2024/03/20")]
    public void FormatCellValue_WithTimestampCast_AppliesSelectedFormat(string? formatString, string expected)
    {
        // Arrange
        const string RawTimestamp = "2024-03-20T14:05:33";

        // Act
        string result = CellDisplayFormatter.FormatCellValue(RawTimestamp, ColumnType.Timestamp, formatString);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("2026-01-01T00:00:01Z", "2026/01/01 00:00")]
    [InlineData("2026-01-01T00:00:01+09:00", "2026/01/01 00:00")]
    [InlineData("2026-01-01T00:00:01-05:00", "2026/01/01 00:00")]
    [InlineData("2026-01-01T00:00:01", "2026/01/01 00:00")]
    public void FormatCellValue_TimestampWithOffset_KeepsWrittenClockTime(string raw, string expected)
    {
        // Arrange

        // Act
        string result = CellDisplayFormatter.FormatCellValue(raw, ColumnType.Timestamp, "yyyy/MM/dd HH:mm");

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("2026-01-01T00:00:01Z", "2026-01-01 00:00 +00:00")]
    [InlineData("2026-01-01T00:00:01+09:00", "2026-01-01 00:00 +09:00")]
    [InlineData("2026-01-01T00:00:01-05:00", "2026-01-01 00:00 -05:00")]
    [InlineData("2026-01-01T00:00:01", "2026-01-01 00:00 +00:00")]
    public void FormatCellValue_TimestampOffsetSpecifier_EmitsOriginalOffset(string raw, string expected)
    {
        // Arrange

        // Act
        string result = CellDisplayFormatter.FormatCellValue(raw, ColumnType.Timestamp, "yyyy-MM-dd HH:mm zzz");

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void FormatCellValue_TimestampOutOfRangeAfterUtcConversion_ReturnsParseFailureLabel()
    {
        // Arrange
        const string raw = "0001-01-01T00:00:00+09:00";

        // Act
        string result = CellDisplayFormatter.FormatCellValue(raw, ColumnType.Timestamp, "yyyy/MM/dd HH:mm");

        // Assert
        result.Should().Be("<invalid>");
    }

    [Theory]
    [InlineData("1,000", "1000")]
    [InlineData("1e5", "100000")]
    [InlineData("(5)", "<invalid>")]
    [InlineData("(5.5)", "<invalid>")]
    [InlineData("5-", "<invalid>")]
    [InlineData("¤5", "<invalid>")]
    public void FormatCellValue_WithFloatingPointCast_ParsesOnlyFloatAndThousandsFormats(string rawValue, string expected)
    {
        // Arrange — the raw value and column type are the complete input

        // Act
        string result = CellDisplayFormatter.FormatCellValue(rawValue, ColumnType.FloatingPoint, formatString: null);

        // Assert
        result.Should().Be(expected);
    }
}

using AwesomeAssertions;
using Refedle.Engine.IO;

namespace Refedle.Tests.Engine.IO;

public sealed class TimestampParserTests
{
    [Theory]
    [InlineData("2026-01-01T00:00:01Z", 2026, 1, 1, 0, 0, 1, 0)]
    [InlineData("2026-01-01T00:00:01+09:00", 2026, 1, 1, 0, 0, 1, 9)]
    [InlineData("2026-01-01T00:00:01-05:00", 2026, 1, 1, 0, 0, 1, -5)]
    [InlineData("2026-01-01T00:00:01", 2026, 1, 1, 0, 0, 1, 0)]
    [InlineData("2026-01-01", 2026, 1, 1, 0, 0, 0, 0)]
    public void TryParse_ValidValues_ReturnsTrueAndKeepsWrittenClockAndOffset(
        string input, int year, int month, int day, int hour, int minute, int second, int offsetHours)
    {
        // Arrange
        TimeSpan expectedOffset = TimeSpan.FromHours(offsetHours);
        DateTime expectedDateTime = new(year, month, day, hour, minute, second);

        // Act
        bool success = TimestampParser.TryParse(input, out DateTimeOffset result);

        // Assert
        success.Should().BeTrue();
        result.DateTime.Should().Be(expectedDateTime);
        result.Offset.Should().Be(expectedOffset);
    }

    [Fact]
    public void TryParse_SameInstantWithDifferentOffsets_AreEqual()
    {
        // Arrange
        TimestampParser.TryParse("2026-01-01T00:00:00Z", out DateTimeOffset a).Should().BeTrue();
        TimestampParser.TryParse("2026-01-01T09:00:00+09:00", out DateTimeOffset b).Should().BeTrue();

        // Act
        bool areEqual = a == b;

        // Assert
        areEqual.Should().BeTrue();
    }

    [Fact]
    public void TryParse_NoOffset_IsTreatedAsUtc()
    {
        // Arrange
        const string input = "2026-01-01T05:00:00";

        // Act
        bool success = TimestampParser.TryParse(input, out DateTimeOffset result);

        // Assert
        success.Should().BeTrue();
        result.UtcDateTime.Should().Be(new DateTime(2026, 1, 1, 5, 0, 0, DateTimeKind.Utc));
    }

    [Theory]
    [InlineData("invalid-date")]
    [InlineData("2024-13-45")]
    [InlineData("")]
    [InlineData("0001-01-01T00:00:00+09:00")]
    [InlineData("9999-12-31T23:00:00-05:00")]
    public void TryParse_InvalidValues_ReturnsFalse(string input)
    {
        // Arrange

        // Act
        bool success = TimestampParser.TryParse(input, out _);

        // Assert
        success.Should().BeFalse();
    }
}

using System.Diagnostics;
using AwesomeAssertions;
using Refedle.Engine.Filtering;
using Refedle.Engine.Models.Actions;

namespace Refedle.Tests.Engine.Filtering;

public sealed class FilterEvaluatorTests
{
    // -------------------------------------------------------------------------
    // Text operators — Equals / NotEquals
    // -------------------------------------------------------------------------

    [Fact]
    public void EvaluateFilter_Equals_MatchingValue_ReturnsTrue()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.Equals,
            Value: "Alice"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("Alice".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void EvaluateFilter_Equals_NonMatchingValue_ReturnsFalse()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.Equals,
            Value: "Alice"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("Bob".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void EvaluateFilter_Equals_CaseInsensitive_ReturnsTrue()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.Equals,
            Value: "alice"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("ALICE".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void EvaluateFilter_NotEquals_MatchingValue_ReturnsFalse()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.NotEquals,
            Value: "Alice"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("Alice".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void EvaluateFilter_NotEquals_NonMatchingValue_ReturnsTrue()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.NotEquals,
            Value: "Alice"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("Bob".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    // -------------------------------------------------------------------------
    // Text operators — Contains / NotContains
    // -------------------------------------------------------------------------

    [Fact]
    public void EvaluateFilter_Contains_ValuePresent_ReturnsTrue()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.Contains,
            Value: "app"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("apple".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void EvaluateFilter_Contains_ValueAbsent_ReturnsFalse()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.Contains,
            Value: "xyz"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("apple".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void EvaluateFilter_Contains_CaseInsensitive_ReturnsTrue()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.Contains,
            Value: "app"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("APPLE".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void EvaluateFilter_NotContains_ValuePresent_ReturnsFalse()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.NotContains,
            Value: "app"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("apple".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void EvaluateFilter_NotContains_ValueAbsent_ReturnsTrue()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.NotContains,
            Value: "xyz"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("apple".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    // -------------------------------------------------------------------------
    // Text operators — StartsWith / EndsWith
    // -------------------------------------------------------------------------

    [Fact]
    public void EvaluateFilter_StartsWith_MatchingPrefix_ReturnsTrue()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.StartsWith,
            Value: "app"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("apple".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void EvaluateFilter_StartsWith_NonMatchingPrefix_ReturnsFalse()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.StartsWith,
            Value: "xyz"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("apple".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void EvaluateFilter_EndsWith_MatchingSuffix_ReturnsTrue()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.EndsWith,
            Value: "ple"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("apple".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void EvaluateFilter_EndsWith_NonMatchingSuffix_ReturnsFalse()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.EndsWith,
            Value: "xyz"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("apple".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    // -------------------------------------------------------------------------
    // Numeric operators — WholeNumber (boundary: threshold = 20)
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("19", false)]   // below threshold
    [InlineData("20", false)]   // at threshold
    [InlineData("21", true)]    // above threshold
    public void EvaluateFilter_GreaterThan_WholeNumber_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: "20"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("19", false)]   // below threshold
    [InlineData("20", true)]    // at threshold
    [InlineData("21", true)]    // above threshold
    public void EvaluateFilter_GreaterThanOrEqual_WholeNumber_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThanOrEqual,
            Value: "20"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("19", true)]    // below threshold
    [InlineData("20", false)]   // at threshold
    [InlineData("21", false)]   // above threshold
    public void EvaluateFilter_LessThan_WholeNumber_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.LessThan,
            Value: "20"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("19", true)]    // below threshold
    [InlineData("20", true)]    // at threshold
    [InlineData("21", false)]   // above threshold
    public void EvaluateFilter_LessThanOrEqual_WholeNumber_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.LessThanOrEqual,
            Value: "20"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void EvaluateFilter_GreaterThan_WholeNumber_InvalidRawValue_ReturnsFalse()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: "20"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("abc".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void EvaluateFilter_GreaterThan_WholeNumber_WhitespaceValue_ReturnsFalse()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: "20"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(" 15 ".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void EvaluateFilter_GreaterThan_WholeNumber_NegativeValues_WorksCorrectly()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: "-10"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("-5".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void EvaluateFilter_GreaterThan_WholeNumber_ZeroBoundary_WorksCorrectly()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: "0"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("0".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    // -------------------------------------------------------------------------
    // Numeric operators — FloatingPoint (boundary: threshold = 2.0)
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("1.9", false)]   // below threshold
    [InlineData("2.0", false)]   // at threshold
    [InlineData("2.1", true)]    // above threshold
    public void EvaluateFilter_GreaterThan_FloatingPoint_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: "2.0"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("1.9", false)]   // below threshold
    [InlineData("2.0", true)]    // at threshold
    [InlineData("2.1", true)]    // above threshold
    public void EvaluateFilter_GreaterThanOrEqual_FloatingPoint_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThanOrEqual,
            Value: "2.0"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("1.9", true)]    // below threshold
    [InlineData("2.0", false)]   // at threshold
    [InlineData("2.1", false)]   // above threshold
    public void EvaluateFilter_LessThan_FloatingPoint_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.LessThan,
            Value: "2.0"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("1.9", true)]    // below threshold
    [InlineData("2.0", true)]    // at threshold
    [InlineData("2.1", false)]   // above threshold
    public void EvaluateFilter_LessThanOrEqual_FloatingPoint_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.LessThanOrEqual,
            Value: "2.0"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void EvaluateFilter_GreaterThan_FloatingPoint_NegativeValues_WorksCorrectly()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: "-10.5"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("-5.3".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    [Theory]
    [InlineData("(5)")]
    [InlineData("(5.5)")]
    [InlineData("5-")]
    [InlineData("¤5")]
    public void EvaluateFilter_LessThan_ParenthesizedOrSignedSuffixRawValue_ReturnsFalse(string rawValue)
    {
        // Arrange — each raw value would satisfy "< 100" if it were read as a number
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.LessThan,
            Value: "100"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Theory]
    [InlineData("(5)")]
    [InlineData("(5.5)")]
    [InlineData("5-")]
    [InlineData("¤5")]
    public void EvaluateFilter_GreaterThan_ParenthesizedOrSignedSuffixThreshold_ReturnsFalse(string threshold)
    {
        // Arrange — the raw value would satisfy "> threshold" if the threshold were read as a number
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: threshold
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("100".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Theory]
    [InlineData("1,000", "1000.5")]
    [InlineData("1e5", "100000.5")]
    public void EvaluateFilter_GreaterThan_FormattedThreshold_ComparesNumerically(string threshold, string rawValue)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: threshold
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    [Theory]
    [InlineData("1,000.5", true)]
    [InlineData("1e5", true)]
    [InlineData("1,000", false)]
    public void EvaluateFilter_GreaterThan_ThousandsSeparatorAndExponent_ParsedAsNumber(string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: "1000.2"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void EvaluateFilter_GreaterThan_FloatingPoint_ScientificNotation_WorksCorrectly()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: "1.5"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("2.5e2".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    // -------------------------------------------------------------------------
    // Timestamp operators (boundary: threshold = 2024-06-15)
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("2024-06-14", false)]   // day before threshold
    [InlineData("2024-06-15", false)]   // at threshold
    [InlineData("2024-06-16", true)]    // day after threshold
    public void EvaluateFilter_GreaterThan_Timestamp_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: FilterOperator.GreaterThan,
            Value: "2024-06-15"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("2024-06-14", false)]   // day before threshold
    [InlineData("2024-06-15", true)]    // at threshold
    [InlineData("2024-06-16", true)]    // day after threshold
    public void EvaluateFilter_GreaterThanOrEqual_Timestamp_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: FilterOperator.GreaterThanOrEqual,
            Value: "2024-06-15"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("2024-06-14", true)]    // day before threshold
    [InlineData("2024-06-15", false)]   // at threshold
    [InlineData("2024-06-16", false)]   // day after threshold
    public void EvaluateFilter_LessThan_Timestamp_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: FilterOperator.LessThan,
            Value: "2024-06-15"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("2024-06-14", true)]    // day before threshold
    [InlineData("2024-06-15", true)]    // at threshold
    [InlineData("2024-06-16", false)]   // day after threshold
    public void EvaluateFilter_LessThanOrEqual_Timestamp_BoundaryValues_ReturnsExpected(
        string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: FilterOperator.LessThanOrEqual,
            Value: "2024-06-15"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void EvaluateFilter_GreaterThan_Timestamp_InvalidRawValue_ReturnsFalse()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: FilterOperator.GreaterThan,
            Value: "2024-01-01"
        );

        // Act
        bool result = FilterEvaluator.EvaluateFilter("not-a-date".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    // -------------------------------------------------------------------------
    // Text column with numeric operators — unsupported, throws
    // -------------------------------------------------------------------------

    [Fact]
    public void EvaluateFilter_GreaterThan_TextColumn_ThrowsUnreachableException()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.GreaterThan,
            Value: "hello"
        );

        // Act
        Action act = () => FilterEvaluator.EvaluateFilter("world".AsSpan(), spec);

        // Assert
        act.Should().Throw<UnreachableException>().WithMessage($"{FilterOperator.GreaterThan} is not supported*");
    }

    [Fact]
    public void EvaluateFilter_LessThan_TextColumn_ThrowsUnreachableException()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.LessThan,
            Value: "hello"
        );

        // Act
        Action act = () => FilterEvaluator.EvaluateFilter("world".AsSpan(), spec);

        // Assert
        act.Should().Throw<UnreachableException>().WithMessage($"{FilterOperator.LessThan} is not supported*");
    }

    // -------------------------------------------------------------------------
    // FilterSpec — per-row type resolution (ComparisonType-based)
    // -------------------------------------------------------------------------

    [Fact]
    public void EvaluateFilter_Text_Equals_MatchingValue_ReturnsTrue()
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: FilterOperator.Equals,
            Value: "hello");

        // Act
        bool result = FilterEvaluator.EvaluateFilter("hello".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    [Theory]
    [InlineData("42", true)]    // whole number: 42 > 40
    [InlineData("40.5", true)]  // floating point: 40.5 > 40 (would be excluded if forced to whole)
    [InlineData("30", false)]   // whole number: 30 > 40 is false
    public void EvaluateFilter_Number_ResolvesTypePerRow(string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: "40");

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void EvaluateFilter_Number_WholeValueWithFractionalThreshold_UsesNumericComparison()
    {
        // Arrange — regression: an integer row value compared against a fractional threshold
        // must still compare (as double), not fail by forcing the threshold into whole-number parsing.
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: FilterOperator.GreaterThan,
            Value: "40.5");

        // Act
        bool result = FilterEvaluator.EvaluateFilter("42".AsSpan(), spec);

        // Assert
        result.Should().BeTrue();
    }

    [Theory]
    [InlineData("1e3", FilterOperator.GreaterThan, "999", true)]
    [InlineData("1.0", FilterOperator.GreaterThanOrEqual, "1", true)]
    [InlineData("1.0", FilterOperator.LessThan, "1", false)]
    [InlineData("9223372036854775808", FilterOperator.GreaterThan, "40", true)]
    [InlineData("-9223372036854775809", FilterOperator.LessThan, "40", true)]
    [InlineData("42", FilterOperator.LessThan, "9223372036854775808", true)]
    [InlineData("42", FilterOperator.GreaterThan, "9223372036854775808", false)]
    [InlineData("9007199254740993", FilterOperator.GreaterThan, "9007199254740992", true)]
    public void EvaluateFilter_NumberComparison_ResolvesWholeOrFloatingPointPerValue(
        string rawValue, FilterOperator op, string threshold, bool expected)
    {
        // Arrange — both sides whole-parseable compares as long, otherwise as double
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: op,
            Value: threshold);

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("2024-06-01", true)]
    [InlineData("2023-01-01", false)]
    public void EvaluateFilter_Timestamp_OrdersChronologically(string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: FilterOperator.GreaterThan,
            Value: "2024-01-01");

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(FilterOperator.GreaterThanOrEqual, "2026-01-01T00:00:00Z", "2026-01-01T09:00:00+09:00", true)]
    [InlineData(FilterOperator.LessThanOrEqual, "2026-01-01T00:00:00Z", "2026-01-01T09:00:00+09:00", true)]
    [InlineData(FilterOperator.GreaterThan, "2026-01-01T00:00:00Z", "2026-01-01T09:00:00+09:00", false)]
    [InlineData(FilterOperator.LessThan, "2026-01-01T00:00:00Z", "2026-01-01T09:00:00+09:00", false)]
    public void EvaluateFilter_Timestamp_SameInstantDifferentOffsets_TreatedAsEqual(
        FilterOperator op, string rawValue, string threshold, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: op,
            Value: threshold);

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(FilterOperator.GreaterThan, "2026-01-01T00:00:00+09:00", "2026-01-01T00:00:00Z", false)]
    [InlineData(FilterOperator.LessThan, "2026-01-01T00:00:00+09:00", "2026-01-01T00:00:00Z", true)]
    public void EvaluateFilter_Timestamp_DifferentInstantsDifferentOffsets_ComparesByInstant(
        FilterOperator op, string rawValue, string threshold, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: op,
            Value: threshold);

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(FilterOperator.GreaterThanOrEqual, "2026-01-01T00:00:00Z", "2026-01-01T05:00:00", false)]
    [InlineData(FilterOperator.LessThan, "2026-01-01T00:00:00Z", "2026-01-01T05:00:00", true)]
    [InlineData(FilterOperator.GreaterThanOrEqual, "2026-01-01T05:00:00", "2026-01-01T05:00:00Z", true)]
    [InlineData(FilterOperator.GreaterThanOrEqual, "2026-01-01T05:00:00", "2026-01-01T14:00:00+09:00", true)]
    public void EvaluateFilter_Timestamp_NoOffsetIsTreatedAsUtc(
        FilterOperator op, string rawValue, string threshold, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: op,
            Value: threshold);

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("0001-01-01T00:00:00+09:00", "2026-01-01T00:00:00Z")]
    [InlineData("2026-01-01T00:00:00Z", "0001-01-01T00:00:00+09:00")]
    public void EvaluateFilter_Timestamp_OutOfRangeAfterUtcConversion_ReturnsFalse(string rawValue, string threshold)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: FilterOperator.LessThan,
            Value: threshold);

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    // -------------------------------------------------------------------------
    // Typed equality — Equals / NotEquals by ComparisonType
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(FilterOperator.Equals, "1.0", "1", true)]
    [InlineData(FilterOperator.NotEquals, "1.0", "1", false)]
    [InlineData(FilterOperator.Equals, "1", "1.0", true)]
    [InlineData(FilterOperator.NotEquals, "1", "1.0", false)]
    [InlineData(FilterOperator.Equals, "1e3", "1000", true)]
    [InlineData(FilterOperator.NotEquals, "1e3", "1000", false)]
    [InlineData(FilterOperator.Equals, "1,000", "1000", true)]
    [InlineData(FilterOperator.NotEquals, "1,000", "1000", false)]
    [InlineData(FilterOperator.Equals, " 42 ", "42", true)]
    [InlineData(FilterOperator.NotEquals, " 42 ", "42", false)]
    [InlineData(FilterOperator.Equals, "2", "1", false)]
    [InlineData(FilterOperator.NotEquals, "2", "1", true)]
    [InlineData(FilterOperator.Equals, "1.5", "1", false)]
    [InlineData(FilterOperator.NotEquals, "1.5", "1", true)]
    public void EvaluateFilter_Number_EqualityOperators_ComparesNumerically(
        FilterOperator op, string rawValue, string value, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: op,
            Value: value);

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(FilterOperator.Equals, "9007199254740993", "9007199254740992", false)]
    [InlineData(FilterOperator.NotEquals, "9007199254740993", "9007199254740992", true)]
    [InlineData(FilterOperator.Equals, "9007199254740993", "9007199254740993", true)]
    [InlineData(FilterOperator.NotEquals, "9007199254740993", "9007199254740993", false)]
    public void EvaluateFilter_Number_EqualityOperators_LargeIntegers_ComparesAsLong(
        FilterOperator op, string rawValue, string value, bool expected)
    {
        // Arrange — beyond 2^53, a double comparison would report these as equal
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: op,
            Value: value);

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(FilterOperator.Equals, "9007199254740993", "9007199254740992.0", true)]
    [InlineData(FilterOperator.NotEquals, "9007199254740993", "9007199254740992.0", false)]
    [InlineData(FilterOperator.Equals, "9007199254740992.0", "9007199254740993", true)]
    [InlineData(FilterOperator.NotEquals, "9007199254740992.0", "9007199254740993", false)]
    public void EvaluateFilter_Number_EqualityOperators_LargeIntegerAgainstDecimalForm_ComparesAsDouble(
        FilterOperator op, string rawValue, string value, bool expected)
    {
        // Arrange — when one side is written in decimal form, the comparison is as double,
        // and 9007199254740993 is rounded to 9007199254740992 and reported as equal. This is accepted.
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: op,
            Value: value);

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(FilterOperator.Equals, "abc")]
    [InlineData(FilterOperator.NotEquals, "abc")]
    [InlineData(FilterOperator.Equals, "")]
    [InlineData(FilterOperator.NotEquals, "")]
    [InlineData(FilterOperator.Equals, "<null>")]
    [InlineData(FilterOperator.NotEquals, "<null>")]
    public void EvaluateFilter_Number_EqualityOperators_UnreadableRawValue_ReturnsFalse(
        FilterOperator op, string rawValue)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: op,
            Value: "1");

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Theory]
    [InlineData(FilterOperator.Equals)]
    [InlineData(FilterOperator.NotEquals)]
    [InlineData(FilterOperator.GreaterThan)]
    [InlineData(FilterOperator.LessThan)]
    [InlineData(FilterOperator.GreaterThanOrEqual)]
    [InlineData(FilterOperator.LessThanOrEqual)]
    public void EvaluateFilter_Number_NaNRawValue_ReturnsFalseForEveryOperator(FilterOperator op)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: op,
            Value: "1");

        // Act
        bool result = FilterEvaluator.EvaluateFilter("NaN".AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Theory]
    [InlineData(FilterOperator.Equals, "Infinity", false)]
    [InlineData(FilterOperator.NotEquals, "Infinity", true)]
    [InlineData(FilterOperator.GreaterThan, "Infinity", true)]
    [InlineData(FilterOperator.NotEquals, "-Infinity", true)]
    [InlineData(FilterOperator.LessThan, "-Infinity", true)]
    public void EvaluateFilter_Number_InfinityRawValue_ComparesAsNumber(
        FilterOperator op, string rawValue, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Number,
            Operator: op,
            Value: "1");

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(FilterOperator.Equals, "2026-01-01T09:00:00+09:00", "2026-01-01T00:00:00Z", true)]
    [InlineData(FilterOperator.NotEquals, "2026-01-01T09:00:00+09:00", "2026-01-01T00:00:00Z", false)]
    [InlineData(FilterOperator.Equals, "2026-01-01T00:00:00+09:00", "2026-01-01T00:00:00Z", false)]
    [InlineData(FilterOperator.NotEquals, "2026-01-01T00:00:00+09:00", "2026-01-01T00:00:00Z", true)]
    [InlineData(FilterOperator.Equals, "2026-01-01T00:00:00", "2026-01-01T00:00:00Z", true)]         // no offset reads as UTC
    [InlineData(FilterOperator.NotEquals, "2026-01-01T00:00:00", "2026-01-01T00:00:00Z", false)]
    [InlineData(FilterOperator.Equals, "2026-01-01T00:00:00Z", "2026-01-01", true)]                  // date-only value is midnight UTC
    [InlineData(FilterOperator.NotEquals, "2026-01-01T00:00:00Z", "2026-01-01", false)]
    [InlineData(FilterOperator.Equals, "2026-01-01T09:00:00+09:00", "2026-01-01", true)]
    [InlineData(FilterOperator.NotEquals, "2026-01-01T09:00:00+09:00", "2026-01-01", false)]
    [InlineData(FilterOperator.Equals, "2026-01-01", "2026-01-01T00:00:00Z", true)]
    [InlineData(FilterOperator.NotEquals, "2026-01-01", "2026-01-01T00:00:00Z", false)]
    [InlineData(FilterOperator.Equals, "2026-01-01T00:00:01Z", "2026-01-01", false)]
    [InlineData(FilterOperator.NotEquals, "2026-01-01T00:00:01Z", "2026-01-01", true)]
    [InlineData(FilterOperator.Equals, "2026-01-01T00:00:00+09:00", "2026-01-01", false)]
    [InlineData(FilterOperator.NotEquals, "2026-01-01T00:00:00+09:00", "2026-01-01", true)]
    public void EvaluateFilter_Timestamp_EqualityOperators_ComparesByInstant(
        FilterOperator op, string rawValue, string value, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: op,
            Value: value);

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(FilterOperator.Equals, "not-a-date")]
    [InlineData(FilterOperator.NotEquals, "not-a-date")]
    [InlineData(FilterOperator.Equals, "")]
    [InlineData(FilterOperator.NotEquals, "")]
    [InlineData(FilterOperator.Equals, "0001-01-01T00:00:00+09:00")] // out of range after UTC conversion
    [InlineData(FilterOperator.NotEquals, "0001-01-01T00:00:00+09:00")]
    public void EvaluateFilter_Timestamp_EqualityOperators_UnreadableRawValue_ReturnsFalse(
        FilterOperator op, string rawValue)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Timestamp,
            Operator: op,
            Value: "2026-01-01");

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }

    [Theory]
    [InlineData(FilterOperator.Equals, "1.0", "1", false)]
    [InlineData(FilterOperator.NotEquals, "1.0", "1", true)]
    [InlineData(FilterOperator.Equals, "2026-01-01T09:00:00+09:00", "2026-01-01T00:00:00Z", false)]
    [InlineData(FilterOperator.NotEquals, "2026-01-01T09:00:00+09:00", "2026-01-01T00:00:00Z", true)]
    [InlineData(FilterOperator.Equals, "NaN", "NaN", true)]
    public void EvaluateFilter_Text_EqualityOperators_ComparesTextAsWritten(
        FilterOperator op, string rawValue, string value, bool expected)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: ComparisonType.Text,
            Operator: op,
            Value: value);

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(ComparisonType.Number, FilterOperator.Contains, "1", "1")]
    [InlineData(ComparisonType.Number, FilterOperator.NotContains, "1", "1")]
    [InlineData(ComparisonType.Number, FilterOperator.StartsWith, "1.5", "1")]
    [InlineData(ComparisonType.Number, FilterOperator.EndsWith, "1.5", "1")]
    [InlineData(ComparisonType.Timestamp, FilterOperator.Contains, "2026-01-01", "2026-01-01")]
    [InlineData(ComparisonType.Timestamp, FilterOperator.NotContains, "2026-01-01", "2026-01-01")]
    [InlineData(ComparisonType.Timestamp, FilterOperator.StartsWith, "2026-01-01", "2026-01-01")]
    [InlineData(ComparisonType.Timestamp, FilterOperator.EndsWith, "2026-01-01", "2026-01-01")]
    public void EvaluateFilter_TypedSubstringOperator_ThrowsUnreachableException(
        ComparisonType comparisonType, FilterOperator op, string rawValue, string value)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: comparisonType,
            Operator: op,
            Value: value);

        // Act
        Action act = () => FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        act.Should().Throw<UnreachableException>().WithMessage($"{op} is not supported*");
    }

    [Theory]
    [InlineData(ComparisonType.Number, "not-a-number", "1")]
    [InlineData(ComparisonType.Number, "NaN", "1")]
    [InlineData(ComparisonType.Timestamp, "not-a-date", "2026-01-01")]
    public void EvaluateFilter_TypedSubstringOperator_UnreadableRawValue_ReturnsFalse(
        ComparisonType comparisonType, string rawValue, string value)
    {
        // Arrange
        FilterSpec spec = new(
            SourceColumnIndex: 0,
            ComparisonType: comparisonType,
            Operator: FilterOperator.Contains,
            Value: value);

        // Act
        bool result = FilterEvaluator.EvaluateFilter(rawValue.AsSpan(), spec);

        // Assert
        result.Should().BeFalse();
    }
}

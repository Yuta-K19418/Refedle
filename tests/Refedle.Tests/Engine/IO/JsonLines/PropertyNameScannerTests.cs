using System.Text;
using AwesomeAssertions;
using Refedle.Engine.IO.JsonLines;

namespace Refedle.Tests.Engine.IO.JsonLines;

public sealed class PropertyNameScannerTests
{
    [Fact]
    public void ScanPropertyNames_WithEmptyInput_LeavesAccumulatorUnchanged()
    {
        // Arrange
        HashSet<string> seen = [];
        List<string> order = [];

        // Act
        PropertyNameScanner.ScanPropertyNames([], seen, order);

        // Assert
        seen.Should().BeEmpty();
        order.Should().BeEmpty();
    }

    [Fact]
    public void ScanPropertyNames_WithSingleLine_AppendsKeysInOrder()
    {
        // Arrange
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> lines = [Encoding.UTF8.GetBytes("""{"b":1,"a":2,"c":3}""")];

        // Act
        PropertyNameScanner.ScanPropertyNames(lines, seen, order);

        // Assert
        order.Should().Equal(["b", "a", "c"]);
        seen.Should().HaveCount(3);
    }

    [Fact]
    public void ScanPropertyNames_AcrossBatchesWithOverlappingKeys_KeepsUnionInFirstAppearanceOrder()
    {
        // Arrange — repeated calls sharing one accumulator, simulating batched reads.
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> firstBatch =
        [
            Encoding.UTF8.GetBytes("""{"a":1,"b":2}"""),
            Encoding.UTF8.GetBytes("""{"b":3,"c":4}"""),
        ];
        List<JsonRawBytes> secondBatch =
        [
            Encoding.UTF8.GetBytes("""{"c":5,"d":6}"""),
            Encoding.UTF8.GetBytes("""{"a":7}"""),
        ];

        // Act
        PropertyNameScanner.ScanPropertyNames(firstBatch, seen, order);
        PropertyNameScanner.ScanPropertyNames(secondBatch, seen, order);

        // Assert
        order.Should().Equal(["a", "b", "c", "d"]);
        seen.Should().HaveCount(4);
    }

    [Fact]
    public void ScanPropertyNames_WithKeyOnlyInLaterBatch_IncludesKey()
    {
        // Arrange
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> firstBatch = [Encoding.UTF8.GetBytes("""{"a":1}""")];
        List<JsonRawBytes> secondBatch = [Encoding.UTF8.GetBytes("""{"a":1,"late":2}""")];

        // Act
        PropertyNameScanner.ScanPropertyNames(firstBatch, seen, order);
        PropertyNameScanner.ScanPropertyNames(secondBatch, seen, order);

        // Assert
        order.Should().Equal(["a", "late"]);
    }

    [Fact]
    public void ScanPropertyNames_WithMalformedLine_SkipsLineWithoutAffectingOthers()
    {
        // Arrange
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> lines =
        [
            Encoding.UTF8.GetBytes("""{"a":1}"""),
            Encoding.UTF8.GetBytes("not valid json"),
            Encoding.UTF8.GetBytes("""{"c":3}"""),
        ];

        // Act
        PropertyNameScanner.ScanPropertyNames(lines, seen, order);

        // Assert
        order.Should().Equal(["a", "c"]);
        seen.Should().HaveCount(2);
    }

    [Fact]
    public void ScanPropertyNames_WithLazyNonListSequence_AppendsKeysInFirstAppearanceOrder()
    {
        // Arrange
        HashSet<string> seen = [];
        List<string> order = [];

        // Act
        PropertyNameScanner.ScanPropertyNames(LazyLines(), seen, order);

        // Assert
        order.Should().Equal(["a", "b", "c", "d"]);
        seen.Should().Contain(["a", "b", "c", "d"]);
        seen.Should().HaveCount(4);
    }

    private static IEnumerable<JsonRawBytes> LazyLines()
    {
        yield return Encoding.UTF8.GetBytes("""{"a":1,"b":2}""");
        yield return Encoding.UTF8.GetBytes("""{"b":3,"c":4}""");
        yield return Encoding.UTF8.GetBytes("""{"d":5}""");
    }

    [Theory]
    [InlineData("""{"a":1,"b":2""")]      // ends after a complete value, object never closed
    [InlineData("""{"a":1,"b":""")]       // breaks mid-value after "b"
    [InlineData("""{"a":1,"b":2,"c""")]   // key truncated after two valid properties
    public void ScanPropertyNames_WithLineMalformedAfterValidProperties_DoesNotKeepPartialNames(string malformedLine)
    {
        // Arrange — "a"/"b" parse before the line breaks; a fully valid line follows it.
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> lines =
        [
            Encoding.UTF8.GetBytes(malformedLine),
            Encoding.UTF8.GetBytes("""{"c":3}"""),
        ];

        // Act
        PropertyNameScanner.ScanPropertyNames(lines, seen, order);

        // Assert — nothing from the malformed line survives; only "c" is registered.
        order.Should().Equal(["c"]);
        seen.Should().HaveCount(1);
    }

    [Theory]
    [InlineData("""{"a":1} trailing""")]
    [InlineData("""{"a":1}{"b":2}""")]
    public void ScanPropertyNames_WithInvalidSuffixAfterObject_DoesNotKeepNames(string malformedLine)
    {
        // Arrange — the object itself is complete, but non-whitespace content follows it.
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> lines =
        [
            Encoding.UTF8.GetBytes(malformedLine),
            Encoding.UTF8.GetBytes("""{"c":3}"""),
        ];

        // Act
        PropertyNameScanner.ScanPropertyNames(lines, seen, order);

        // Assert
        order.Should().Equal(["c"]);
        seen.Should().Equal(["c"]);
    }

    [Theory]
    [InlineData("""{"a":1}   """)]
    [InlineData("{\"a\":1}\t")]
    public void ScanPropertyNames_WithTrailingWhitespaceAfterObject_KeepsNames(string line)
    {
        // Arrange — whitespace after the closing brace is legal and must not discard the line.
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> lines = [Encoding.UTF8.GetBytes(line)];

        // Act
        PropertyNameScanner.ScanPropertyNames(lines, seen, order);

        // Assert
        order.Should().Equal(["a"]);
        seen.Should().Equal(["a"]);
    }

    [Theory]
    [InlineData("[1,2,3]")]
    [InlineData("42")]
    [InlineData("\"hello\"")]
    [InlineData("")]
    public void ScanPropertyNames_WithNonObjectLine_SkipsLine(string line)
    {
        // Arrange
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> lines =
        [
            Encoding.UTF8.GetBytes("""{"a":1}"""),
            Encoding.UTF8.GetBytes(line),
            Encoding.UTF8.GetBytes("""{"c":3}"""),
        ];

        // Act
        PropertyNameScanner.ScanPropertyNames(lines, seen, order);

        // Assert
        order.Should().Equal(["a", "c"]);
        seen.Should().HaveCount(2);
    }

    [Fact]
    public void ScanPropertyNames_WithNestedObjectAndArrayValues_DoesNotIncludeNestedKeys()
    {
        // Arrange
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> lines = [Encoding.UTF8.GetBytes("""{"a":{"nested":1},"b":[1,2],"c":3}""")];

        // Act
        PropertyNameScanner.ScanPropertyNames(lines, seen, order);

        // Assert
        order.Should().Equal(["a", "b", "c"]);
        seen.Should().HaveCount(3);
    }

    [Theory]
    [InlineData("""{"a":"x","b":1} garbage""")]
    [InlineData("""{"b":1,"a":""")]
    [InlineData("[1]")]
    [InlineData("   ")]
    public void ScanPropertyNames_WithInvalidLineAfterValidLine_SkipsOnlyTheInvalidLine(string invalidLine)
    {
        // Arrange
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> lines =
        [
            Encoding.UTF8.GetBytes("""{"a":1}"""),
            Encoding.UTF8.GetBytes(invalidLine),
        ];

        // Act
        PropertyNameScanner.ScanPropertyNames(lines, seen, order);

        // Assert — the invalid line contributes nothing; only "a" remains
        order.Should().Equal(["a"]);
        seen.Should().Equal(["a"]);
    }

    [Fact]
    public void ScanPropertyNames_WithInvalidUtf8InLineValue_SkipsOnlyThatLine()
    {
        // Arrange — 0xFF never occurs in UTF-8
        byte[] invalidUtf8Line = [.. "{\"b\":\""u8, 0xFF, .. "\"}"u8];
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> lines =
        [
            Encoding.UTF8.GetBytes("""{"a":1}"""),
            invalidUtf8Line,
        ];

        // Act
        PropertyNameScanner.ScanPropertyNames(lines, seen, order);

        // Assert
        order.Should().Equal(["a"]);
        seen.Should().Equal(["a"]);
    }

    [Fact]
    public void ScanPropertyNames_WithInvalidUtf8InLineKey_SkipsOnlyThatLine()
    {
        // Arrange — 0xFF never occurs in UTF-8
        byte[] invalidUtf8Line = [.. "{\"b"u8, 0xFF, .. "\":1}"u8];
        HashSet<string> seen = [];
        List<string> order = [];
        List<JsonRawBytes> lines =
        [
            Encoding.UTF8.GetBytes("""{"a":1}"""),
            invalidUtf8Line,
        ];

        // Act
        PropertyNameScanner.ScanPropertyNames(lines, seen, order);

        // Assert
        order.Should().Equal(["a"]);
        seen.Should().Equal(["a"]);
    }
}

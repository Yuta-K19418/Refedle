using System.Text;
using AwesomeAssertions;
using Refedle.Engine.IO;
using Refedle.Engine.IO.Json;

namespace Refedle.Tests.Engine.IO.Json;

public sealed class JsonObjectCellExtractorTests
{
    [Fact]
    public void ExtractCell_StringValue_ReturnsUnquotedString()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"name\": \"Alice\"}"u8;
        ReadOnlySpan<byte> columnName = "name"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("Alice");
    }

    [Fact]
    public void ExtractCell_EscapedStringValue_ResolvesEscapeSequences()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"memo\": \"caf\\u00e9 \\u8336\\n\\\"quoted\\\" \\ud83d\\ude00\"}"u8;
        ReadOnlySpan<byte> columnName = "memo"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("café 茶\n\"quoted\" 😀");
    }

    [Fact]
    public void ExtractCell_EscapedValueWithInvalidUtf8_ReturnsRawText()
    {
        // Arrange: the value token contains both an escape and an invalid UTF-8 byte (0xFF)
        byte[] line = [.. "{\"memo\": \"a\\nb"u8, 0xFF, .. "\"}"u8];
        ReadOnlySpan<byte> columnName = "memo"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("a\\nb\uFFFD");
    }

    [Fact]
    public void ExtractCell_UnescapedInvalidUtf8Value_ReturnsReplacementText()
    {
        // Arrange: bytes 0xC3 0x28 are not a valid UTF-8 sequence
        byte[] line = [.. "{\"memo\": \""u8, 0xC3, 0x28, .. "\"}"u8];
        ReadOnlySpan<byte> columnName = "memo"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("\uFFFD(");
    }

    [Fact]
    public void ExtractCell_IntegerValue_ReturnsNumberAsString()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"id\": 42}"u8;
        ReadOnlySpan<byte> columnName = "id"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("42");
    }

    [Fact]
    public void ExtractCell_DecimalValue_ReturnsNumberAsString()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"price\": 3.14}"u8;
        ReadOnlySpan<byte> columnName = "price"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("3.14");
    }

    [Theory]
    [InlineData("1.50")]
    [InlineData("1e3")]
    [InlineData("1.5E+3")]
    [InlineData("-0")]
    public void ExtractCell_NumberWithNotation_ReturnsTokenTextAsWritten(string rawNumber)
    {
        // Arrange
        byte[] line = Encoding.UTF8.GetBytes($"{{\"value\": {rawNumber}}}");
        ReadOnlySpan<byte> columnName = "value"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be(rawNumber);
    }

    [Fact]
    public void ExtractCell_IntegerBeyondInt64Range_ReturnsExactDigits()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"id\": 12345678901234567890}"u8;
        ReadOnlySpan<byte> columnName = "id"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("12345678901234567890");
    }

    [Fact]
    public void ExtractCell_TrueValue_ReturnsTrueString()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"active\": true}"u8;
        ReadOnlySpan<byte> columnName = "active"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("True");
    }

    [Fact]
    public void ExtractCell_FalseValue_ReturnsFalseString()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"active\": false}"u8;
        ReadOnlySpan<byte> columnName = "active"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("False");
    }

    [Fact]
    public void ExtractCell_NullValue_ReturnsNullPlaceholder()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"value\": null}"u8;
        ReadOnlySpan<byte> columnName = "value"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Null);
        text.Should().Be("<null>");
    }

    [Fact]
    public void ExtractCell_NestedObject_ReturnsCollapsedPreview()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"address\": {\"city\": \"Tokyo\"}}"u8;
        ReadOnlySpan<byte> columnName = "address"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("{Object: 1 properties}");
    }

    [Fact]
    public void ExtractCell_Array_ReturnsCollapsedPreview()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"tags\": [\"a\", \"b\"]}"u8;
        ReadOnlySpan<byte> columnName = "tags"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("[Array: 2 items]");
    }

    [Fact]
    public void ExtractCell_EmptyObject_ReturnsCollapsedPreview()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"address\": {}}"u8;
        ReadOnlySpan<byte> columnName = "address"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("{Object: 0 properties}");
    }

    [Fact]
    public void ExtractCell_EmptyArray_ReturnsCollapsedPreview()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"tags\": []}"u8;
        ReadOnlySpan<byte> columnName = "tags"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("[Array: 0 items]");
    }

    [Fact]
    public void ExtractCell_ObjectWithNestedContainer_ReturnsDirectPropertyCount()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"address\": {\"city\": \"Tokyo\", \"coords\": {\"lat\": 1, \"lng\": 2}}}"u8;
        ReadOnlySpan<byte> columnName = "address"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("{Object: 2 properties}");
    }

    [Fact]
    public void ExtractCell_MissingKey_ReturnsNullPlaceholder()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"id\": 1}"u8;
        ReadOnlySpan<byte> columnName = "name"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Missing);
        text.Should().Be("<null>");
    }

    [Fact]
    public void ExtractCell_MalformedJson_ReturnsErrorPlaceholder()
    {
        // Arrange
        ReadOnlySpan<byte> line = "not-json"u8;
        ReadOnlySpan<byte> columnName = "id"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Invalid);
        text.Should().Be("<error>");
    }

    [Fact]
    public void ExtractCell_EmptyLine_ReturnsErrorPlaceholder()
    {
        // Arrange
        ReadOnlySpan<byte> line = [];
        ReadOnlySpan<byte> columnName = "id"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Invalid);
        text.Should().Be("<error>");
    }

    [Fact]
    public void ExtractCell_StringLiteralNullPlaceholder_ReturnsValuePresence()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"v\": \"<null>\"}"u8;
        ReadOnlySpan<byte> columnName = "v"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("<null>");
    }

    [Fact]
    public void ExtractCell_StringLiteralErrorPlaceholder_ReturnsValuePresence()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"v\": \"<error>\"}"u8;
        ReadOnlySpan<byte> columnName = "v"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("<error>");
    }

    [Fact]
    public void ExtractCell_TopLevelArray_ReturnsInvalidPresence()
    {
        // Arrange
        ReadOnlySpan<byte> line = "[1, 2]"u8;
        ReadOnlySpan<byte> columnName = "v"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Invalid);
        text.Should().Be("<error>");
    }

    [Fact]
    public void ExtractCell_ScalarLine_ReturnsInvalidPresence()
    {
        // Arrange
        ReadOnlySpan<byte> line = "42"u8;
        ReadOnlySpan<byte> columnName = "v"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Invalid);
        text.Should().Be("<error>");
    }

    [Fact]
    public void ExtractCell_BrokenBeforeTargetValue_ReturnsInvalidPresence()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"a\": tru, \"v\": 1}"u8;
        ReadOnlySpan<byte> columnName = "v"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Invalid);
        text.Should().Be("<error>");
    }

    [Fact]
    public void ExtractCell_KeyWithoutValue_ReturnsInvalidPresence()
    {
        // Arrange
        ReadOnlySpan<byte> line = "{\"v\""u8;
        ReadOnlySpan<byte> columnName = "v"u8;

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, columnName);

        // Assert
        presence.Should().Be(CellPresence.Invalid);
        text.Should().Be("<error>");
    }

    [Theory]
    [InlineData("", "1")]
    [InlineData(" ", "x")]
    public void ExtractCell_EmptyOrWhitespaceColumnName_ReturnsThatKeysValue(string columnName, string expected)
    {
        // Arrange
        byte[] line = "{\"\": 1, \" \": \"x\", \"a\": 2}"u8.ToArray();

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, Encoding.UTF8.GetBytes(columnName));

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be(expected);
    }

    [Fact]
    public void ExtractCell_EscapedWhitespaceKey_MatchesTheUnescapedColumnName()
    {
        // Arrange
        byte[] line = "{\"\\t\": 1, \" \": 2}"u8.ToArray();

        // Act
        (CellPresence presence, string text) = JsonObjectCellExtractor.ExtractCell(line, "\t"u8);

        // Assert
        presence.Should().Be(CellPresence.Value);
        text.Should().Be("1");
    }

    [Theory]
    [InlineData("\"abc\"", CellPresence.Value, "abc")]
    [InlineData("\"caf\\u00e9\"", CellPresence.Value, "café")]
    [InlineData("1.50", CellPresence.Value, "1.50")]
    [InlineData("1e3", CellPresence.Value, "1e3")]
    [InlineData("true", CellPresence.Value, "True")]
    [InlineData("false", CellPresence.Value, "False")]
    [InlineData("null", CellPresence.Null, "<null>")]
    [InlineData("""{"a":1,"b":2}""", CellPresence.Value, "{Object: 2 properties}")]
    [InlineData("[1,2,3]", CellPresence.Value, "[Array: 3 items]")]
    public void ExtractValue_EachValueKind_ReturnsPresenceAndDisplayText(string json, CellPresence presence, string text)
    {
        // Arrange
        byte[] valueBytes = Encoding.UTF8.GetBytes(json);

        // Act
        (CellPresence actualPresence, string actualText) = JsonObjectCellExtractor.ExtractValue(valueBytes);

        // Assert
        actualPresence.Should().Be(presence);
        actualText.Should().Be(text);
    }
}

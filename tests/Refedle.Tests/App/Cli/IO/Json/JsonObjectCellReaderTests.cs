using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine.IO;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed class JsonObjectCellReaderTests
{
    private static CellData ReadValue(string valueJson, PooledValueBuffer valueBuffer) =>
        JsonObjectCellReader.ReadValue(Encoding.UTF8.GetBytes(valueJson), valueBuffer);

    [Fact]
    public void ReadValue_MultipleValuesReadSequentially_KeepsEachValueValidWhenRead()
    {
        // Arrange
        using PooledValueBuffer valueBuffer = new();

        // Act — consume each cell's text immediately (the RecordProcessor pattern) so buffer
        // reuse across calls cannot corrupt a value before it is read; the first CellData is
        // held to also assert its signals, which outlive the buffer contents.
        CellData firstCell = ReadValue("1.50", valueBuffer);
        string first = firstCell.Value.ToString();
        string second = ReadValue("\"hello\"", valueBuffer).Value.ToString();

        // Assert
        firstCell.Presence.Should().Be(CellPresence.Value);
        firstCell.Encoding.Should().Be(CellEncoding.Raw);
        first.Should().Be("1.50");
        second.Should().Be("hello");
    }

    [Fact]
    public void ReadValue_StringExceedingInitialBuffer_ReturnsFullValue()
    {
        // Arrange
        string longValue = new('x', 300); // > MinimumSize (256), forces buffer growth
        using PooledValueBuffer valueBuffer = new();

        // Establish the initial 256-char buffer with the short first value.
        _ = ReadValue("\"hi\"", valueBuffer).Value.Length;

        // Act
        CellData cell = ReadValue($"\"{longValue}\"", valueBuffer);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.PlainText);
        cell.Value.ToString().Should().Be(longValue);
    }

    [Fact]
    public void ReadValue_StringWithEscapeSequences_ReturnsResolvedText()
    {
        // Arrange
        using PooledValueBuffer valueBuffer = new();

        // Act
        CellData cell = ReadValue("""
            "line1\n\"quoted\""
            """, valueBuffer);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.PlainText);
        cell.Value.ToString().Should().Be("line1\n\"quoted\"");
    }

    [Fact]
    public void ReadValue_EmptyString_ReturnsEmptyValueWithoutError()
    {
        // Arrange
        using PooledValueBuffer valueBuffer = new();

        // Act — an empty string exercises Reserve's Math.Max(MinimumSize, 0) floor.
        CellData cell = ReadValue("\"\"", valueBuffer);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.PlainText);
        cell.Value.ToString().Should().Be(string.Empty);
    }

    [Fact]
    public void ReadValue_AfterBufferDisposal_ThrowsObjectDisposedException()
    {
        // Arrange
        PooledValueBuffer valueBuffer = new();
        valueBuffer.Dispose();

        // Act
        Action act = () => { _ = ReadValue("1.50", valueBuffer); };

        // Assert — Reserve's guard catches the disposed buffer before any write.
        act.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void ReadValue_AfterWarmUp_AllocatesZeroBytes()
    {
        // Arrange
        byte[] valueBytes = Encoding.UTF8.GetBytes("1.50");
        using PooledValueBuffer valueBuffer = new();

        // Warm up so the one-time pooled-buffer Reserve happens before measurement.
        _ = JsonObjectCellReader.ReadValue(valueBytes, valueBuffer).Value.Length;

        // Act — steady-state ReadValue reuses the buffer and must allocate nothing.
        long before = GC.GetAllocatedBytesForCurrentThread();
        CellData cell = JsonObjectCellReader.ReadValue(valueBytes, valueBuffer);
        long after = GC.GetAllocatedBytesForCurrentThread();

        // Assert
        (after - before).Should().Be(0);
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Value.Length.Should().Be("1.50".Length);
    }

    [Fact]
    public void ReadValue_StringWithUtf8Characters_ReturnsFullText()
    {
        // Arrange
        string value = "日本語😀"; // CJK characters plus a surrogate-pair emoji
        using PooledValueBuffer valueBuffer = new();

        // Act
        CellData cell = ReadValue($"\"{value}\"", valueBuffer);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.PlainText);
        cell.Value.ToString().Should().Be(value);
    }

    [Fact]
    public void ReadValue_EscapedUnicodeStringValue_ReturnsDecodedText()
    {
        // Arrange — \uXXXX escapes including a surrogate pair; CopyString must decode them.
        using PooledValueBuffer valueBuffer = new();

        // Act
        CellData cell = ReadValue("""
            "\u65e5\u672c\u8a9e\ud83d\ude00"
            """, valueBuffer);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.PlainText);
        cell.Value.ToString().Should().Be("日本語😀");
    }

    [Theory]
    [InlineData("""{"text":"日本語😀"}""")]
    [InlineData("""["日本語😀"]""")]
    public void ReadValue_RawStructuredValueWithUtf8_ReturnsFullRawText(string rawValue)
    {
        // Arrange
        using PooledValueBuffer valueBuffer = new();

        // Act
        CellData cell = ReadValue(rawValue, valueBuffer);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.Raw);
        cell.Value.ToString().Should().Be(rawValue);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public void ReadValue_BooleanToken_ReturnsValueBoolean(string token)
    {
        // Arrange
        using PooledValueBuffer valueBuffer = new();

        // Act
        CellData cell = ReadValue(token, valueBuffer);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.Boolean);
        cell.Value.ToString().Should().Be(token);
    }

    [Fact]
    public void ReadValue_NullToken_ReturnsNullPresence()
    {
        // Arrange
        using PooledValueBuffer valueBuffer = new();

        // Act
        CellData cell = ReadValue("null", valueBuffer);

        // Assert
        cell.Presence.Should().Be(CellPresence.Null);
    }

    [Theory]
    [InlineData("\"a\\nb\"", CellPresence.Value, "a\nb")]
    [InlineData("1.50", CellPresence.Value, "1.50")]
    [InlineData("true", CellPresence.Value, "true")]
    [InlineData("false", CellPresence.Value, "false")]
    [InlineData("null", CellPresence.Null, "")]
    [InlineData("""{"a":1}""", CellPresence.Value, """{"a":1}""")]
    [InlineData("[1,2]", CellPresence.Value, "[1,2]")]
    public void ReadValue_EachValueKind_ReturnsDecodedCell(string json, CellPresence presence, string text)
    {
        // Arrange
        using PooledValueBuffer valueBuffer = new();
        byte[] valueBytes = Encoding.UTF8.GetBytes(json);

        // Act
        CellData cell = JsonObjectCellReader.ReadValue(valueBytes, valueBuffer);

        // Assert
        cell.Presence.Should().Be(presence);
        cell.Value.ToString().Should().Be(text);
    }

    // No Numeric case: a JSON number keeps its source text as Raw.
    // Numeric is only for text classified as a number, such as CSV cells.
    [Theory]
    [InlineData("\"x\"", CellEncoding.PlainText)]
    [InlineData("1", CellEncoding.Raw)]
    [InlineData("{}", CellEncoding.Raw)]
    [InlineData("[]", CellEncoding.Raw)]
    [InlineData("true", CellEncoding.Boolean)]
    [InlineData("false", CellEncoding.Boolean)]
    internal void ReadValue_EachValueKind_ReturnsEncoding(string json, CellEncoding encoding)
    {
        // Arrange
        using PooledValueBuffer valueBuffer = new();
        byte[] valueBytes = Encoding.UTF8.GetBytes(json);

        // Act
        CellData cell = JsonObjectCellReader.ReadValue(valueBytes, valueBuffer);

        // Assert
        cell.Encoding.Should().Be(encoding);
    }
}

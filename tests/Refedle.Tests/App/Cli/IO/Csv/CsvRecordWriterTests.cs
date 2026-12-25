using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Csv;
using Refedle.Engine;
using Refedle.Engine.IO;

namespace Refedle.Tests.App.Cli.IO.Csv;

public sealed class CsvRecordWriterTests
{
    private static readonly BatchOutputSchema _outputSchema = new(
        [new BatchOutputColumn("value", "value")],
        []);

    private static readonly BatchOutputSchema _threeColumnSchema = new(
        [
            new BatchOutputColumn("a", "a"),
            new BatchOutputColumn("b", "b,\"c\""),
            new BatchOutputColumn("c", "名前"),
        ],
        []);

    // CSV output is always plain text, so Encoding is ignored; only Presence matters.
    // CellPresence is internal, so each case is standalone.
    [Fact]
    public async Task WriteCellData_Value_WritesEscapedValue()
    {
        // Arrange
        const string value = "hello, world";

        // Act
        byte[] output = await WriteSingleCellAndReadAsync(CellPresence.Value, value);

        // Assert
        output.Should().Equal(Utf8("\"hello, world\"\n"));
    }

    [Theory]
    [InlineData("plain", "plain\n")]
    [InlineData("", "\"\"\n")]
    [InlineData("\"", "\"\"\"\"\n")]
    [InlineData("\"start", "\"\"\"start\"\n")]
    [InlineData("end\"", "\"end\"\"\"\n")]
    [InlineData("a\"\"b", "\"a\"\"\"\"b\"\n")]
    [InlineData("a,b", "\"a,b\"\n")]
    [InlineData("a\nb", "\"a\nb\"\n")]
    [InlineData("a\rb", "\"a\rb\"\n")]
    [InlineData("日本語😀", "日本語😀\n")]
    [InlineData("😀\"東京\",🎉", "\"😀\"\"東京\"\",🎉\"\n")]
    public async Task WriteCellData_VariousValues_WritesExpectedBytes(string value, string expected)
    {
        // Arrange

        // Act
        byte[] output = await WriteSingleCellAndReadAsync(CellPresence.Value, value);

        // Assert
        output.Should().Equal(Utf8(expected));
    }

    // Built in code because an unpaired surrogate cannot be stored in attribute arguments.
    [Fact]
    public async Task WriteCellData_UnpairedSurrogateBeforeQuote_WritesReplacementCharacter()
    {
        // Arrange
        string value = new(['\ud83d', '"']);

        // Act
        byte[] output = await WriteSingleCellAndReadAsync(CellPresence.Value, value);

        // Assert
        output.Should().Equal(Utf8("\"\ufffd\"\"\"\n"));
    }

    [Fact]
    public async Task WriteCellData_Null_WritesEmpty()
    {
        // Arrange
        const CellPresence presence = CellPresence.Null;

        // Act
        byte[] output = await WriteSingleCellAndReadAsync(presence);

        // Assert
        output.Should().Equal(Utf8("\n"));
    }

    [Fact]
    public async Task WriteCellData_Missing_WritesEmpty()
    {
        // Arrange
        const CellPresence presence = CellPresence.Missing;

        // Act
        byte[] output = await WriteSingleCellAndReadAsync(presence);

        // Assert
        output.Should().Equal(Utf8("\n"));
    }

    [Fact]
    public async Task WriteCellData_Invalid_WritesEmpty()
    {
        // Arrange
        const CellPresence presence = CellPresence.Invalid;

        // Act
        byte[] output = await WriteSingleCellAndReadAsync(presence);

        // Assert
        output.Should().Equal(Utf8("\n"));
    }

    // CsvRecordWriter never reads Encoding for a Value cell — the CSV text is written as-is
    // regardless of how the reader classified it.
    [Theory]
    [InlineData("007", CellEncoding.Numeric)]
    [InlineData("TRUE", CellEncoding.Boolean)]
    [InlineData("[1]", CellEncoding.Raw)]
    internal async Task WriteCellData_ValueWithEncoding_PreservesCsvText(string value, CellEncoding encoding)
    {
        // Arrange

        // Act
        byte[] output = await WriteSingleCellAndReadAsync(CellPresence.Value, value, encoding);

        // Assert
        output.Should().Equal(Utf8($"{value}\n"));
    }

    [Fact]
    public async Task WriteEndRecordAsync_WithHeaderAndMultipleColumns_WritesLfTerminatedUtf8WithoutBom()
    {
        // Arrange
        using MemoryStream stream = new();
        using CsvRecordWriter writer = new(stream, _threeColumnSchema);

        // Act
        await writer.WriteHeaderAsync(default);
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData("1", CellPresence.Value));
        writer.WriteCellData(1, new CellData("", CellPresence.Missing));
        writer.WriteCellData(2, new CellData("3", CellPresence.Value));
        await writer.WriteEndRecordAsync(default);
        await writer.FlushAsync(default);

        // Assert
        stream.ToArray().Should().Equal(Utf8("a,\"b,\"\"c\"\"\",名前\n1,,3\n"));
    }

    [Fact]
    public async Task WriteEndRecordAsync_WithRecordOver64KbFollowedByShortRecord_WritesBothCompletely()
    {
        // Arrange
        string longValue = string.Concat(Enumerable.Repeat("東\"京😀", 10_000));
        string escapedLongValue = string.Concat(Enumerable.Repeat("東\"\"京😀", 10_000));
        using MemoryStream stream = new();
        using CsvRecordWriter writer = new(stream, _outputSchema);

        // Act
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData(longValue, CellPresence.Value));
        await writer.WriteEndRecordAsync(default);
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData("x", CellPresence.Value));
        await writer.WriteEndRecordAsync(default);
        await writer.FlushAsync(default);

        // Assert
        stream.ToArray().Should().Equal(Utf8($"\"{escapedLongValue}\"\nx\n"));
    }

    [Fact]
    public async Task WriteFooterAsync_IsNoOp()
    {
        // Arrange
        using MemoryStream stream = new();
        using CsvRecordWriter writer = new(stream, _outputSchema);
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData("x", CellPresence.Value));
        await writer.WriteEndRecordAsync(default);

        // Act
        await writer.WriteFooterAsync(default);
        await writer.FlushAsync(default);

        // Assert — no closing frame is appended.
        stream.ToArray().Should().Equal(Utf8("x\n"));
    }

    [Fact]
    public void ThrowIfDisposed_AfterDispose_ThrowsWithConcreteTypeName()
    {
        // Arrange
        using MemoryStream stream = new();
        CsvRecordWriter writer = new(stream, _outputSchema);
        writer.Dispose();

        // Act
        Action act = () => writer.ThrowIfDisposed();

        // Assert
        ObjectDisposedException exception = act.Should().Throw<ObjectDisposedException>().Which;
        exception.ObjectName.Should().Be(typeof(CsvRecordWriter).FullName);
    }

    [Fact]
    public void Dispose_CalledTwice_DisposesStreamWithoutThrowing()
    {
        // Arrange
        using MemoryStream stream = new();
        CsvRecordWriter writer = new(stream, _outputSchema);
        writer.Dispose();

        // Act
        Action act = () => writer.Dispose();

        // Assert
        act.Should().NotThrow();
        stream.CanWrite.Should().BeFalse();
    }

    [Fact]
    public async Task DisposeAsync_CalledTwice_DisposesStreamWithoutThrowing()
    {
        // Arrange
        using MemoryStream stream = new();
        CsvRecordWriter writer = new(stream, _outputSchema);
        await writer.DisposeAsync();

        // Act
        Func<Task> act = async () => await writer.DisposeAsync();

        // Assert
        await act.Should().NotThrowAsync();
        stream.CanWrite.Should().BeFalse();
    }

    [Fact]
    public async Task WriteStartRecordAsync_OnCopyAfterOriginalDisposed_ThrowsObjectDisposedException()
    {
        // Arrange — struct copies share the pooled buffer, which must not be usable once returned.
        using MemoryStream stream = new();
        CsvRecordWriter writer = new(stream, _outputSchema);
        CsvRecordWriter copy = writer;
        await writer.DisposeAsync();
        await copy.WriteStartRecordAsync(default);

        // Act
        Action act = () => copy.WriteCellData(0, new CellData("x", CellPresence.Value));

        // Assert
        act.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public async Task WriteEndRecordAsync_OnDefaultInstance_DoesNothing()
    {
        // Arrange
        CsvRecordWriter writer = default;

        // Act
        Func<Task> act = async () =>
        {
            await writer.WriteHeaderAsync(default);
            await writer.WriteStartRecordAsync(default);
            writer.WriteCellData(0, new CellData("x", CellPresence.Value));
            await writer.WriteEndRecordAsync(default);
            await writer.FlushAsync(default);
        };

        // Assert
        await act.Should().NotThrowAsync();
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static async Task<byte[]> WriteSingleCellAndReadAsync(CellPresence presence, string value = "", CellEncoding encoding = CellEncoding.PlainText)
    {
        using MemoryStream stream = new();
        using CsvRecordWriter writer = new(stream, _outputSchema);

        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData(value, presence, encoding));
        await writer.WriteEndRecordAsync(default);
        await writer.FlushAsync(default);

        return stream.ToArray();
    }
}

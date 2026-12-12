using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.IO.Json;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed class JsonLinesRecordWriterTests
{
    private static readonly BatchOutputSchema _outputSchema = new(
        [new BatchOutputColumn("value", "value")],
        []);

    // Cell-encoding branches are covered by JsonCellWriterTests; this exercises the JSON Lines
    // record framing (one object per line, trailing newline) and the delegation to JsonCellWriter.
    [Fact]
    public async Task WriteRecord_WithSingleCell_WritesJsonObjectLineWithNewline()
    {
        // Arrange
        using MemoryStream stream = new();
        using JsonLinesRecordWriter writer = new(stream, _outputSchema);
        await writer.WriteStartRecordAsync(default);

        // Act
        writer.WriteCellData(0, new CellData("hello", CellPresence.Value, CellEncoding.PlainText));
        await writer.WriteEndRecordAsync(default);
        await writer.FlushAsync(default);

        // Assert
        string output = Encoding.UTF8.GetString(stream.ToArray());
        output.Should().Be("{\"value\":\"hello\"}\n");
    }

    [Fact]
    public async Task WriteMultipleRecords_WritesOneObjectPerLine()
    {
        // Arrange
        using MemoryStream stream = new();
        using JsonLinesRecordWriter writer = new(stream, _outputSchema);

        // Act
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData("a", CellPresence.Value, CellEncoding.PlainText));
        await writer.WriteEndRecordAsync(default);
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData("b", CellPresence.Value, CellEncoding.PlainText));
        await writer.WriteEndRecordAsync(default);
        await writer.WriteFooterAsync(default);
        await writer.FlushAsync(default);

        // Assert
        string output = Encoding.UTF8.GetString(stream.ToArray());
        output.Should().Be("{\"value\":\"a\"}\n{\"value\":\"b\"}\n");
    }

    [Fact]
    public async Task WriteFooterAsync_IsNoOp()
    {
        // Arrange
        using MemoryStream stream = new();
        using JsonLinesRecordWriter writer = new(stream, _outputSchema);
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData("x", CellPresence.Value, CellEncoding.PlainText));
        await writer.WriteEndRecordAsync(default);

        // Act
        await writer.WriteFooterAsync(default);
        await writer.FlushAsync(default);

        // Assert — no closing frame is appended.
        string output = Encoding.UTF8.GetString(stream.ToArray());
        output.Should().Be("{\"value\":\"x\"}\n");
    }

    [Fact]
    public void ThrowIfDisposed_AfterDispose_ThrowsWithConcreteTypeName()
    {
        // Arrange
        using MemoryStream stream = new();
        JsonLinesRecordWriter writer = new(stream, _outputSchema);
        writer.Dispose();

        // Act
        Action act = () => writer.ThrowIfDisposed();

        // Assert
        ObjectDisposedException exception = act.Should().Throw<ObjectDisposedException>().Which;
        exception.ObjectName.Should().Be(typeof(JsonLinesRecordWriter).FullName);
    }
}

using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.IO;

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
    public async Task PublicMethods_AfterDispose_ThrowWithConcreteTypeName()
    {
        // Arrange
        using DisposeCountingStream stream = new();
        JsonLinesRecordWriter writer = new(stream, _outputSchema);
        writer.Dispose();
        Func<Task>[] calls =
        [
            () =>
            {
                writer.ThrowIfDisposed();
                return Task.CompletedTask;
            },
            async () => await writer.WriteHeaderAsync(default),
            async () => await writer.WriteStartRecordAsync(default),
            () =>
            {
                writer.WriteCellData(0, new CellData("x", CellPresence.Value));
                return Task.CompletedTask;
            },
            async () => await writer.WriteEndRecordAsync(default),
            async () => await writer.WriteFooterAsync(default),
            async () => await writer.FlushAsync(default),
        ];

        // Act
        Exception?[] exceptions = await Task.WhenAll(calls.Select(call => Record.ExceptionAsync(call)));

        // Assert
        exceptions.Should().AllSatisfy(exception =>
            exception.Should().BeOfType<ObjectDisposedException>()
                .Which.ObjectName.Should().Be(typeof(JsonLinesRecordWriter).FullName));
    }

    [Fact]
    public void Dispose_CalledTwice_DisposesStreamOnce()
    {
        // Arrange
        using DisposeCountingStream stream = new();
        JsonLinesRecordWriter writer = new(stream, _outputSchema);
        writer.Dispose();

        // Act
        writer.Dispose();

        // Assert
        stream.DisposeCount.Should().Be(1);
    }

    [Fact]
    public void Dispose_StreamDisposeThrows_PropagatesException()
    {
        // Arrange
        using FailingFirstDisposeStream stream = new();
        JsonLinesRecordWriter writer = new(stream, _outputSchema);

        // Act
        Action act = () => writer.Dispose();

        // Assert
        act.Should().ThrowExactly<IOException>();
    }

    [Fact]
    public void Dispose_RetriedAfterStreamDisposeThrew_MarksWriterDisposed()
    {
        // Arrange
        using FailingFirstDisposeStream stream = new();
        JsonLinesRecordWriter writer = new(stream, _outputSchema);
        _ = Record.Exception(() => writer.Dispose());

        // Act
        writer.Dispose();

        // Assert
        Action act = () => writer.ThrowIfDisposed();
        act.Should().ThrowExactly<ObjectDisposedException>();
    }

    [Fact]
    public void Dispose_CalledAfterSuccessfulRetry_DoesNotDisposeStreamAgain()
    {
        // Arrange
        using FailingFirstDisposeStream stream = new();
        JsonLinesRecordWriter writer = new(stream, _outputSchema);
        _ = Record.Exception(() => writer.Dispose());
        writer.Dispose();

        // Act
        writer.Dispose();

        // Assert — one failed attempt and one successful retry
        stream.DisposeCount.Should().Be(2);
    }

    [Fact]
    public async Task WriteStartRecordAsync_OnCopyAfterOriginalDisposed_ThrowsObjectDisposedException()
    {
        // Arrange — struct copies share the JSON writer, which must not be usable once disposed.
        using MemoryStream stream = new();
        JsonLinesRecordWriter writer = new(stream, _outputSchema);
        JsonLinesRecordWriter copy = writer;
        writer.Dispose();

        // Act
        Func<Task> act = async () => await copy.WriteStartRecordAsync(default);

        // Assert
        await act.Should().ThrowAsync<ObjectDisposedException>();
    }
}

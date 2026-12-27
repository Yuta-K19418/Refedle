using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.IO;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed class JsonArrayRecordWriterTests
{
    private static readonly BatchOutputSchema _oneColumn = new(
        [new BatchOutputColumn("value", "value")],
        []);

    [Fact]
    public async Task WriteArray_WithNoRecords_WritesEmptyArray()
    {
        // Arrange
        using MemoryStream stream = new();
        using JsonArrayRecordWriter writer = new(stream, _oneColumn);

        // Act
        await writer.WriteHeaderAsync(default);
        await writer.WriteFooterAsync(default);
        await writer.FlushAsync(default);

        // Assert
        Encoding.UTF8.GetString(stream.ToArray()).Should().Be("[]");
    }

    [Fact]
    public async Task WriteArray_WithSingleRecord_WrapsTheObjectInArrayBrackets()
    {
        // Arrange
        using MemoryStream stream = new();
        using JsonArrayRecordWriter writer = new(stream, _oneColumn);

        // Act
        await writer.WriteHeaderAsync(default);
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData("a", CellPresence.Value, CellEncoding.PlainText));
        await writer.WriteEndRecordAsync(default);
        await writer.WriteFooterAsync(default);
        await writer.FlushAsync(default);

        // Assert
        Encoding.UTF8.GetString(stream.ToArray()).Should().Be("""[{"value":"a"}]""");
    }

    [Fact]
    public async Task WriteArray_WithMultipleRecords_SeparatesObjectsWithCommas()
    {
        // Arrange
        using MemoryStream stream = new();
        using JsonArrayRecordWriter writer = new(stream, _oneColumn);

        // Act
        await writer.WriteHeaderAsync(default);
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData("a", CellPresence.Value, CellEncoding.PlainText));
        await writer.WriteEndRecordAsync(default);
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData("b", CellPresence.Value, CellEncoding.PlainText));
        await writer.WriteEndRecordAsync(default);
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData("c", CellPresence.Value, CellEncoding.PlainText));
        await writer.WriteEndRecordAsync(default);
        await writer.WriteFooterAsync(default);
        await writer.FlushAsync(default);

        // Assert
        Encoding.UTF8.GetString(stream.ToArray())
            .Should().Be("""[{"value":"a"},{"value":"b"},{"value":"c"}]""");
    }

    [Fact]
    public async Task WriteArray_WithMultiColumnRecord_WritesEveryColumnAsAProperty()
    {
        // Arrange
        BatchOutputSchema twoColumns = new(
            [new BatchOutputColumn("id", "id"), new BatchOutputColumn("name", "name")],
            []);
        using MemoryStream stream = new();
        using JsonArrayRecordWriter writer = new(stream, twoColumns);

        // Act
        await writer.WriteHeaderAsync(default);
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData("1", CellPresence.Value, CellEncoding.Numeric));
        writer.WriteCellData(1, new CellData("Alice", CellPresence.Value, CellEncoding.PlainText));
        await writer.WriteEndRecordAsync(default);
        await writer.WriteFooterAsync(default);
        await writer.FlushAsync(default);

        // Assert
        Encoding.UTF8.GetString(stream.ToArray()).Should().Be("""[{"id":1,"name":"Alice"}]""");
    }

    [Fact]
    public async Task WriteArray_WithMissingCell_WritesValidEmptyObjectWithoutBreakingFraming()
    {
        // Arrange
        using MemoryStream stream = new();
        using JsonArrayRecordWriter writer = new(stream, _oneColumn);

        // Act
        await writer.WriteHeaderAsync(default);
        await writer.WriteStartRecordAsync(default);
        writer.WriteCellData(0, new CellData([], CellPresence.Missing));
        await writer.WriteEndRecordAsync(default);
        await writer.WriteFooterAsync(default);
        await writer.FlushAsync(default);

        // Assert
        Encoding.UTF8.GetString(stream.ToArray()).Should().Be("[{}]");
    }

    [Fact]
    public async Task PublicMethods_AfterDispose_ThrowWithConcreteTypeName()
    {
        // Arrange
        using DisposeCountingStream stream = new();
        JsonArrayRecordWriter writer = new(stream, _oneColumn);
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
                .Which.ObjectName.Should().Be(typeof(JsonArrayRecordWriter).FullName));
    }

    [Fact]
    public void Dispose_CalledTwice_DisposesStreamOnce()
    {
        // Arrange
        using DisposeCountingStream stream = new();
        JsonArrayRecordWriter writer = new(stream, _oneColumn);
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
        JsonArrayRecordWriter writer = new(stream, _oneColumn);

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
        JsonArrayRecordWriter writer = new(stream, _oneColumn);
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
        JsonArrayRecordWriter writer = new(stream, _oneColumn);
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
        JsonArrayRecordWriter writer = new(stream, _oneColumn);
        JsonArrayRecordWriter copy = writer;
        writer.Dispose();

        // Act
        Func<Task> act = async () => await copy.WriteStartRecordAsync(default);

        // Assert
        await act.Should().ThrowAsync<ObjectDisposedException>();
    }
}

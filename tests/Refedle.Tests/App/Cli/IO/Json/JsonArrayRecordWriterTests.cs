using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.IO.Json;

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
    public void ThrowIfDisposed_AfterDispose_ThrowsWithConcreteTypeName()
    {
        // Arrange
        using MemoryStream stream = new();
        JsonArrayRecordWriter writer = new(stream, _oneColumn);
        writer.Dispose();

        // Act
        Action act = () => writer.ThrowIfDisposed();

        // Assert
        ObjectDisposedException exception = act.Should().Throw<ObjectDisposedException>().Which;
        exception.ObjectName.Should().Be(typeof(JsonArrayRecordWriter).FullName);
    }

    [Fact]
    public async Task WriteFooterAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        using MemoryStream stream = new();
        JsonArrayRecordWriter writer = new(stream, _oneColumn);
        writer.Dispose();

        // Act
        Func<Task> act = async () => await writer.WriteFooterAsync(default);

        // Assert
        await act.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task WriteFooterAsync_AfterDisposeAsync_ThrowsObjectDisposedException()
    {
        // Arrange
        using MemoryStream stream = new();
        JsonArrayRecordWriter writer = new(stream, _oneColumn);
        await writer.DisposeAsync();

        // Act
        Func<Task> act = async () => await writer.WriteFooterAsync(default);

        // Assert
        await act.Should().ThrowAsync<ObjectDisposedException>();
    }
}

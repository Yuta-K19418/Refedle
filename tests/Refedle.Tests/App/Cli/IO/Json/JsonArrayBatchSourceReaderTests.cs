using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine.IO.JsonArray;
using Refedle.TestHelpers.IO;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed class JsonArrayBatchSourceReaderTests : IDisposable
{
    private readonly TempFileCollection _tempFiles = new();

    public void Dispose() => _tempFiles.Dispose();

    [Fact]
    public void ReadNextBatch_ReturnsRawElementBytes()
    {
        // Arrange
        string path = CreateFile("""[{"id":1},{"id":2},{"id":3}]""");
        using ElementReader reader = new(path);
        using JsonArrayBatchSourceReader source = new(reader);

        // Act
        IReadOnlyList<JsonRawBytes> batch = source.ReadNextBatch(3, CancellationToken.None).RowBytes;

        // Assert
        batch.Select(b => Encoding.UTF8.GetString(b.Span))
            .Should().Equal(["""{"id":1}""", """{"id":2}""", """{"id":3}"""]);
    }

    [Fact]
    public void ReadNextBatch_WithUtf8Bom_FirstRowExcludesTheBom()
    {
        // Arrange — a UTF-8 BOM prefixes the root array and must not appear in the first element's bytes.
        string path = _tempFiles.ReservePath(".json");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("""[{"id":1},{"id":2}]""")]);
        using ElementReader reader = new(path);
        using JsonArrayBatchSourceReader source = new(reader);

        // Act
        IReadOnlyList<JsonRawBytes> batch = source.ReadNextBatch(2, CancellationToken.None).RowBytes;

        // Assert
        batch.Select(b => Encoding.UTF8.GetString(b.Span))
            .Should().Equal(["""{"id":1}""", """{"id":2}"""]);
    }

    [Fact]
    public void ReadNextBatch_CalledRepeatedly_ContinuesWhereThePreviousCallStopped()
    {
        // Arrange
        string path = CreateFile("""[{"id":1},{"id":2},{"id":3},{"id":4},{"id":5}]""");
        using ElementReader reader = new(path);
        using JsonArrayBatchSourceReader source = new(reader);

        // Act
        List<string> first = ReadStrings(source, 2);
        List<string> second = ReadStrings(source, 2);
        List<string> third = ReadStrings(source, 2);
        List<string> fourth = ReadStrings(source, 2);

        // Assert
        first.Should().Equal(["""{"id":1}""", """{"id":2}"""]);
        second.Should().Equal(["""{"id":3}""", """{"id":4}"""]);
        third.Should().Equal(["""{"id":5}"""]);
        fourth.Should().BeEmpty();
    }

    [Fact]
    public void ReadNextBatch_FetchZero_ReturnsEmptyWithoutConsumingRows()
    {
        // Arrange
        string path = CreateFile("""[{"id":1}]""");
        using ElementReader reader = new(path);
        using JsonArrayBatchSourceReader source = new(reader);

        // Act
        IReadOnlyList<JsonRawBytes> empty = source.ReadNextBatch(0, CancellationToken.None).RowBytes;
        List<string> next = ReadStrings(source, 1);

        // Assert
        empty.Should().BeEmpty();
        next.Should().Equal(["""{"id":1}"""]);
    }

    [Fact]
    public void ReadNextBatch_NegativeFetch_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        string path = CreateFile("""[{"id":1}]""");
        using ElementReader reader = new(path);
        using JsonArrayBatchSourceReader source = new(reader);

        // Act
        Action act = () => source.ReadNextBatch(-1, CancellationToken.None);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ReadNextBatch_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        string path = CreateFile("""[{"id":1}]""");
        using ElementReader reader = new(path);
        JsonArrayBatchSourceReader source = new(reader);
        source.ReadNextBatch(1, CancellationToken.None);
        source.Dispose();

        // Act
        Action act = () => source.ReadNextBatch(1, CancellationToken.None);

        // Assert
        act.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void Dispose_CalledTwice_DoesNotThrow()
    {
        // Arrange
        string path = CreateFile("""[{"id":1}]""");
        using ElementReader reader = new(path);
        JsonArrayBatchSourceReader source = new(reader);
        source.Dispose();

        // Act
        Action act = () => source.Dispose();

        // Assert
        act.Should().NotThrow();
    }

    private static List<string> ReadStrings(JsonArrayBatchSourceReader source, int fetch) =>
        [.. source.ReadNextBatch(fetch, CancellationToken.None).RowBytes.Select(b => Encoding.UTF8.GetString(b.Span))];

    private string CreateFile(string content)
    {
        string path = _tempFiles.ReservePath(".json");
        File.WriteAllText(path, content);
        return path;
    }
}

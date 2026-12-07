using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine.IO.JsonArray;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed class JsonArrayBatchSourceReaderTests : IDisposable
{
    private readonly List<string> _tempFiles = [];

    public void Dispose()
    {
        foreach (string path in _tempFiles)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void ReadNextBatch_ReturnsRawElementBytes()
    {
        // Arrange
        string path = CreateFile("""[{"id":1},{"id":2},{"id":3}]""");
        using ElementReader reader = new(path);
        using JsonArrayBatchSourceReader source = new(reader);

        // Act
        IReadOnlyList<JsonRawBytes> batch = source.ReadNextBatch(3);

        // Assert
        batch.Select(b => Encoding.UTF8.GetString(b.Span))
            .Should().Equal(["""{"id":1}""", """{"id":2}""", """{"id":3}"""]);
    }

    [Fact]
    public void ReadNextBatch_WithUtf8Bom_FirstRecordExcludesTheBom()
    {
        // Arrange — a UTF-8 BOM prefixes the root array and must not appear in the first element's bytes.
        // GetTempFileName would leave its 0-byte tmp file behind, so build the path from a Guid instead.
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("""[{"id":1},{"id":2}]""")]);
        _tempFiles.Add(path);
        using ElementReader reader = new(path);
        using JsonArrayBatchSourceReader source = new(reader);

        // Act
        IReadOnlyList<JsonRawBytes> batch = source.ReadNextBatch(2);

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
    public void ReadNextBatch_FetchZero_ReturnsEmptyWithoutConsumingRecords()
    {
        // Arrange
        string path = CreateFile("""[{"id":1}]""");
        using ElementReader reader = new(path);
        using JsonArrayBatchSourceReader source = new(reader);

        // Act
        IReadOnlyList<JsonRawBytes> empty = source.ReadNextBatch(0);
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
        Action act = () => source.ReadNextBatch(-1);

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
        source.ReadNextBatch(1);
        source.Dispose();

        // Act
        Action act = () => source.ReadNextBatch(1);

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
        [.. source.ReadNextBatch(fetch).Select(b => Encoding.UTF8.GetString(b.Span))];

    private string CreateFile(string content)
    {
        string path = Path.ChangeExtension(Path.GetTempFileName(), ".json");
        File.WriteAllText(path, content);
        _tempFiles.Add(path);
        return path;
    }
}

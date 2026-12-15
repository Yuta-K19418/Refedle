using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine.IO.JsonLines;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed class JsonLinesBatchSourceReaderTests : IDisposable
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
    public void ReadNextBatch_ReturnsRawLineBytes()
    {
        // Arrange
        string path = CreateFile("{\"id\":1}\n{\"id\":2}\n{\"id\":3}\n");
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

        // Act
        IReadOnlyList<JsonRawBytes> batch = source.ReadNextBatch(3);

        // Assert
        batch.Select(b => Encoding.UTF8.GetString(b.Span))
            .Should().Equal(["""{"id":1}""", """{"id":2}""", """{"id":3}"""]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void ReadNextBatch_BlankLinesBetweenRecords_ReturnsOnlyNonBlankLines(string blankLine)
    {
        // Arrange
        string content = $"{{\"id\":1}}\n{blankLine}\n{{\"id\":2}}\n";
        string path = CreateFile(content);
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

        // Act
        List<string> batch = ReadStrings(source, 3);

        // Assert
        batch.Should().Equal(["""{"id":1}""", """{"id":2}"""]);
    }

    [Fact]
    public void ReadNextBatch_CrlfBlankLine_ReturnsOnlyNonBlankLines()
    {
        // Arrange
        string content = "{\"id\":1}\r\n\r\n{\"id\":2}\r\n";
        string path = CreateFile(content);
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

        // Act
        List<string> batch = ReadStrings(source, 3);

        // Assert
        batch.Should().Equal(["""{"id":1}""", """{"id":2}"""]);
    }

    [Fact]
    public void ReadNextBatch_TrailingEmptyLines_ReturnsOnlyNonBlankLines()
    {
        // Arrange
        string content = "{\"id\":1}\n{\"id\":2}\n\n\n";
        string path = CreateFile(content);
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

        // Act
        List<string> batch = ReadStrings(source, 3);

        // Assert
        batch.Should().Equal(["""{"id":1}""", """{"id":2}"""]);
    }

    [Fact]
    public void ReadNextBatch_BlankLinesSpanningBatchBoundary_FillsBatchWithNonBlankLines()
    {
        // Arrange
        string content = "{\"id\":1}\n\n{\"id\":2}\n   \n{\"id\":3}\n";
        string path = CreateFile(content);
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

        // Act
        List<string> first = ReadStrings(source, 2);
        List<string> second = ReadStrings(source, 2);
        List<string> third = ReadStrings(source, 2);

        // Assert
        first.Should().Equal(["""{"id":1}""", """{"id":2}"""]);
        second.Should().Equal(["""{"id":3}"""]);
        third.Should().BeEmpty();
    }

    [Theory]
    [InlineData("\n   \n\t\n")]
    [InlineData("\n")]
    public void ReadNextBatch_WhitespaceOnlyFile_ReturnsEmptyBatch(string content)
    {
        // Arrange
        string path = CreateFile(content);
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

        // Act
        List<string> batch = ReadStrings(source, 3);

        // Assert
        batch.Should().BeEmpty();
    }

    [Fact]
    public void ReadNextBatch_WithUtf8Bom_FirstRecordExcludesTheBom()
    {
        // Arrange — a UTF-8 BOM prefixes the first line and must not appear in its raw bytes.
        // GetTempFileName would leave its 0-byte tmp file behind, so build the path from a Guid instead.
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.jsonl");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("{\"id\":1}\n{\"id\":2}\n")]);
        _tempFiles.Add(path);
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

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
        string path = CreateFile("{\"id\":1}\n{\"id\":2}\n{\"id\":3}\n{\"id\":4}\n{\"id\":5}\n");
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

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
        string path = CreateFile("{\"id\":1}\n");
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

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
        string path = CreateFile("{\"id\":1}\n");
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

        // Act
        Action act = () => source.ReadNextBatch(-1);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ReadNextBatch_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        string path = CreateFile("{\"id\":1}\n");
        using RowReader reader = new(path);
        JsonLinesBatchSourceReader source = new(reader);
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
        string path = CreateFile("{\"id\":1}\n");
        using RowReader reader = new(path);
        JsonLinesBatchSourceReader source = new(reader);
        source.Dispose();

        // Act
        Action act = () => source.Dispose();

        // Assert
        act.Should().NotThrow();
    }

    private static List<string> ReadStrings(JsonLinesBatchSourceReader source, int fetch) =>
        [.. source.ReadNextBatch(fetch).Select(b => Encoding.UTF8.GetString(b.Span))];

    private string CreateFile(string content)
    {
        string path = Path.ChangeExtension(Path.GetTempFileName(), ".jsonl");
        File.WriteAllText(path, content);
        _tempFiles.Add(path);
        return path;
    }
}

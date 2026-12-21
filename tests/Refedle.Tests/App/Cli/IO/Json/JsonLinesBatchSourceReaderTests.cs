using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine.IO.JsonLines;
using Refedle.TestHelpers.IO;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed class JsonLinesBatchSourceReaderTests : IDisposable
{
    private readonly TempFileCollection _tempFiles = new();

    public void Dispose() => _tempFiles.Dispose();

    [Fact]
    public void ReadNextBatch_ReturnsRawLineBytes()
    {
        // Arrange
        string path = CreateFile("{\"id\":1}\n{\"id\":2}\n{\"id\":3}\n");
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

        // Act
        IReadOnlyList<JsonRawBytes> batch = source.ReadNextBatch(3, CancellationToken.None);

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
        string path = _tempFiles.ReservePath(".jsonl");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("{\"id\":1}\n{\"id\":2}\n")]);
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

        // Act
        IReadOnlyList<JsonRawBytes> batch = source.ReadNextBatch(2, CancellationToken.None);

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
        IReadOnlyList<JsonRawBytes> empty = source.ReadNextBatch(0, CancellationToken.None);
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
        Action act = () => source.ReadNextBatch(-1, CancellationToken.None);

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
        string path = CreateFile("{\"id\":1}\n");
        using RowReader reader = new(path);
        JsonLinesBatchSourceReader source = new(reader);
        source.Dispose();

        // Act
        Action act = () => source.Dispose();

        // Assert
        act.Should().NotThrow();
    }

    [Fact]
    public void ReadNextBatch_MalformedLines_ReturnsOnlySingleValueLines()
    {
        // Arrange
        string path = CreateFile("{\"id\":1} garbage\n{\"id\":\n12\n[1]\n{\"id\":2}\r\n");
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);

        // Act
        List<string> result = ReadStrings(source, 10);

        // Assert
        result.Should().Equal("12", "[1]", "{\"id\":2}");
    }

    [Theory]
    [InlineData("{\"id\":\n{\"id\":\n")]
    [InlineData("{\"id\":1}\n{\"id\":\n{\"id\":\n")]
    public void ReadNextBatch_CancelledTokenWithInvalidLines_ThrowsOperationCanceledException(string content)
    {
        // Arrange
        string path = CreateFile(content);
        using RowReader reader = new(path);
        using JsonLinesBatchSourceReader source = new(reader);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act
        Action act = () => source.ReadNextBatch(10, cts.Token);

        // Assert
        act.Should().Throw<OperationCanceledException>();
    }

    private static List<string> ReadStrings(JsonLinesBatchSourceReader source, int fetch) =>
        [.. source.ReadNextBatch(fetch, CancellationToken.None).Select(b => Encoding.UTF8.GetString(b.Span))];

    private string CreateFile(string content)
    {
        string path = _tempFiles.ReservePath(".jsonl");
        File.WriteAllText(path, content);
        return path;
    }
}

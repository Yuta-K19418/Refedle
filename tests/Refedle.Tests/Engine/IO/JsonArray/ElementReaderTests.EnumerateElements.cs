using System.Globalization;
using System.Text;
using AwesomeAssertions;
using Refedle.Engine.IO.JsonArray;

namespace Refedle.Tests.Engine.IO.JsonArray;

public sealed partial class ElementReaderTests
{
    public static TheoryData<int> BoundaryCutPositions { get; } = [.. Enumerable.Range(0, 21)];

    public static TheoryData<int> MultibyteCutPositions { get; } = [.. Enumerable.Range(0, 14)];

    private const int BufferSize = 1024 * 1024;

    private static List<string> ToStrings(IEnumerable<JsonRawBytes> elements) =>
        [.. elements.Select(e => Encoding.UTF8.GetString(e.Span))];

    // The first element is a string of a's; after it come a comma and restAfterComma. The t bytes
    // following the comma are placed at the tail of the first 1 MiB fill, so the buffer boundary
    // cuts into restAfterComma after its t-th byte (t = 0 puts the comma itself last in the fill).
    private static byte[] BuildFileCrossingBufferBoundary(int bytesAfterCommaInFirstBuffer, string restAfterComma)
    {
        string firstElement = "\"" + new string('a', BufferSize - 4 - bytesAfterCommaInFirstBuffer) + "\"";
        return Encoding.UTF8.GetBytes($"[{firstElement},{restAfterComma}");
    }

    [Fact]
    public void EnumerateElements_EmptyArray_ReturnsNothing()
    {
        // Arrange
        WriteTestContent("[]");
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void EnumerateElements_ArrayWithOnlyWhitespace_ReturnsNothing()
    {
        // Arrange
        WriteTestContent("  [ \n\t ]  \n");
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void EnumerateElements_ObjectElements_ReturnsEachObjectInOrder()
    {
        // Arrange
        WriteTestContent("""[{"a":1},{"a":2},{"a":3}]""");
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().Equal("""{"a":1}""", """{"a":2}""", """{"a":3}""");
    }

    [Fact]
    public void EnumerateElements_MixedPrimitiveAndNestedElements_ReturnsExactElementBytes()
    {
        // Arrange
        WriteTestContent("""[1,"two",true,null,[3,4],{"k":[5,{"z":6}]},-7.5e2]""");
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().Equal("1", "\"two\"", "true", "null", "[3,4]", """{"k":[5,{"z":6}]}""", "-7.5e2");
    }

    [Fact]
    public void EnumerateElements_WhitespaceAroundElements_ExcludesWhitespaceFromElementBytes()
    {
        // Arrange
        WriteTestContent("  [\r\n  { \"a\" : 1 } ,\n\t[ 2 ] ,\n  3\n]\n");
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().Equal("{ \"a\" : 1 }", "[ 2 ]", "3");
    }

    [Fact]
    public void EnumerateElements_WithUtf8Bom_ReturnsElementsFromAfterTheBom()
    {
        // Arrange
        WriteTestContent("""[{"a":1},{"a":2}]""", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().Equal("""{"a":1}""", """{"a":2}""");
    }

    [Fact]
    public void EnumerateElements_FileWithOnlyUtf8Bom_ReturnsNothing()
    {
        // Arrange — only the 3 BOM bytes: reading starts at offset 3, which equals the file length,
        // so the first FillBuffer returns zero bytes and the enumeration ends without an exception.
        File.WriteAllBytes(_testFilePath, [0xEF, 0xBB, 0xBF]);
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(BoundaryCutPositions))]
    public void EnumerateElements_EscapedStringAcrossBufferBoundary_ReturnsExactElements(int bytesAfterCommaInFirstBuffer)
    {
        // Arrange — a 20-char escaped token is cut at every byte position; escapes must pass through unresolved.
        const string token = "\"ab\\\"cd\\\\ef\\u00e9gh\"";
        File.WriteAllBytes(
            _testFilePath,
            BuildFileCrossingBufferBoundary(bytesAfterCommaInFirstBuffer, token + ",{\"after\":1}]"));
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().HaveCount(3);
        result[0].Length.Should().Be(BufferSize - 4 - bytesAfterCommaInFirstBuffer + 2);
        result[1].Should().Be(token);
        result[2].Should().Be("""{"after":1}""");
    }

    [Theory]
    [MemberData(nameof(MultibyteCutPositions))]
    public void EnumerateElements_MultibyteStringAcrossBufferBoundary_ReturnsExactElements(int bytesAfterCommaInFirstBuffer)
    {
        // Arrange — the token is 13 UTF-8 bytes; cutting inside a multibyte char must not corrupt it.
        const string token = "\"aé日😀z\"";
        File.WriteAllBytes(
            _testFilePath,
            BuildFileCrossingBufferBoundary(bytesAfterCommaInFirstBuffer, token + ",{\"after\":1}]"));
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().HaveCount(3);
        result[1].Should().Be(token);
        result[2].Should().Be("""{"after":1}""");
    }

    [Theory]
    [InlineData(1_048_573)]
    [InlineData(1_048_574)]
    public void EnumerateElements_StringTokenJustBelowBufferSize_ReturnsTheWholeToken(int aCount)
    {
        // Arrange — the token is at most exactly the buffer size, which is the largest readable.
        File.WriteAllBytes(_testFilePath, Encoding.UTF8.GetBytes("[\"" + new string('a', aCount) + "\"]"));
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().HaveCount(1);
        result[0].Should().Be("\"" + new string('a', aCount) + "\"");
    }

    [Fact]
    public void EnumerateElements_StringTokenOneByteOverBufferSize_ThrowsNotSupportedException()
    {
        // Arrange — one byte over the buffer size is one byte past the supported maximum.
        File.WriteAllBytes(_testFilePath, Encoding.UTF8.GetBytes("[\"" + new string('a', BufferSize - 1) + "\"]"));
        using ElementReader reader = new(_testFilePath);

        // Act
        Action act = () => ToStrings(reader.EnumerateElements());

        // Assert
        act.Should().Throw<NotSupportedException>();
    }

    [Theory]
    [InlineData("\"tail", 0)]
    [InlineData("\"tail", 1)]
    [InlineData("\"tail", 3)]
    [InlineData("\"tail", 5)]
    [InlineData("\"ab\\xcd\"]", 1)]
    [InlineData("\"ab\\xcd\"]", 3)]
    [InlineData("\"ab\\xcd\"]", 4)]
    [InlineData("{\"id\":1,\"name\":\"bc\"", 1)]
    [InlineData("{\"id\":1,\"name\":\"bc\"", 4)]
    [InlineData("{\"id\":1,\"name\":\"bc\"", 7)]
    public void EnumerateElements_MalformedInputAcrossBufferBoundary_ThrowsJsonException(string restAfterComma, int bytesAfterCommaInFirstBuffer)
    {
        // Arrange — malformed tokens cut at the buffer boundary must surface as JsonException,
        // not as a corrupted element.
        File.WriteAllBytes(
            _testFilePath,
            BuildFileCrossingBufferBoundary(bytesAfterCommaInFirstBuffer, restAfterComma));
        using ElementReader reader = new(_testFilePath);

        // Act
        Action act = () => ToStrings(reader.EnumerateElements());

        // Assert
        act.Should().Throw<System.Text.Json.JsonException>();
    }

    [Fact]
    public void EnumerateElements_ManyElementsSpanningBufferBoundaries_ReturnsEveryElementOnceInOrder()
    {
        // Arrange — ~2.6 MB of small objects crosses the 1 MB buffer boundary at least twice, so
        // elements are cut mid-token and carried over into the next fill.
        const int elementCount = 150_000;
        WriteTestContent("[" + string.Join(",", Enumerable.Range(0, elementCount)
            .Select(i => $$"""{"id":{{i}},"name":"item-{{i}}"}""")) + "]");
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        new FileInfo(_testFilePath).Length.Should().BeGreaterThan(2 * 1024 * 1024);
        result.Should().HaveCount(elementCount);
        result.Should().Equal(Enumerable.Range(0, elementCount)
            .Select(i => $$"""{"id":{{i}},"name":"item-{{i}}"}"""));
    }

    [Fact]
    public void EnumerateElements_SingleElementLargerThanBuffer_ReturnsCompleteElement()
    {
        // Arrange — one inner array of ~1.4 MB exceeds the buffer; its tokens are small, so only the
        // element as a whole is larger than 1 MB.
        const int numberCount = 300_000;
        string numbers = string.Join(",", Enumerable.Range(0, numberCount)
            .Select(i => i.ToString(CultureInfo.InvariantCulture)));
        WriteTestContent($"[[{numbers}],{{\"after\":1}}]");
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().HaveCount(2);
        result[0].Should().Be($"[{numbers}]");
        result[1].Should().Be("""{"after":1}""");
    }

    [Fact]
    public void EnumerateElements_ReturnsSameElementsAsReadElementsFromTheFirstCheckpoint()
    {
        // Arrange
        const int elementCount = 2_500;
        WriteTestContent("[" + string.Join(",", Enumerable.Range(0, elementCount)
            .Select(i => $$"""{"id":{{i}},"tags":[{{i}},"x"]}""")) + "]");
        (long byteOffset, int rowOffset) = GetFirstCheckpoint(_testFilePath);
        using ElementReader reader = new(_testFilePath);

        // Act
        List<string> enumerated = ToStrings(reader.EnumerateElements());
        List<string> read = ToStrings(reader.ReadElements(byteOffset, rowOffset, elementCount));

        // Assert
        enumerated.Should().Equal(read);
    }

    [Fact]
    public void EnumerateElements_StringLargerThanBuffer_ThrowsNotSupportedException()
    {
        // Arrange
        WriteTestContent($"[\"{new string('a', 1024 * 1024 + 10)}\"]");
        using ElementReader reader = new(_testFilePath);

        // Act
        Action act = () => ToStrings(reader.EnumerateElements());

        // Assert
        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void EnumerateElements_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        WriteTestContent("[1]");
        ElementReader reader = new(_testFilePath);
        reader.Dispose();

        // Act
        Action act = () => ToStrings(reader.EnumerateElements());

        // Assert
        act.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void EnumerateElements_DisposedWhileEnumerating_ThrowsObjectDisposedException()
    {
        // Arrange
        WriteTestContent("[1,2,3]");
        ElementReader reader = new(_testFilePath);
        using IEnumerator<JsonRawBytes> elements = reader.EnumerateElements().GetEnumerator();
        elements.MoveNext().Should().BeTrue();
        reader.Dispose();

        // Act
        Action act = () => elements.MoveNext();

        // Assert
        act.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void EnumerateElements_AbandonedEnumeration_ReleasesTheBufferAndAllowsANewEnumeration()
    {
        // Arrange
        WriteTestContent("[1,2,3]");
        using ElementReader reader = new(_testFilePath);
        using (IEnumerator<JsonRawBytes> abandoned = reader.EnumerateElements().GetEnumerator())
        {
            abandoned.MoveNext().Should().BeTrue();
        }

        // Act
        List<string> result = ToStrings(reader.EnumerateElements());

        // Assert
        result.Should().Equal("1", "2", "3");
    }
}

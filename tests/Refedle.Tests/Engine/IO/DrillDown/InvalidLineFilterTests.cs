using System.Text;
using AwesomeAssertions;
using Refedle.Engine.IO.DrillDown;

namespace Refedle.Tests.Engine.IO.DrillDown;

public sealed class InvalidLineFilterTests
{
    [Fact]
    public void SkipInvalidLines_NullLines_ThrowsArgumentNullException()
    {
        // Arrange

        // Act
        Action act = () => InvalidLineFilter.SkipInvalidLines(lines: null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void SkipInvalidLines_EmptySequence_ReturnsEmpty()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = [];

        // Act
        IEnumerable<JsonRawBytes> result = InvalidLineFilter.SkipInvalidLines(lines);

        // Assert
        result.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\r")]
    [InlineData("\n")]
    [InlineData(" \t\r\n")]
    public void SkipInvalidLines_WhitespaceOnlyLine_ReturnsEmpty(string line)
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = [ToRawBytes(line)];

        // Act
        IEnumerable<JsonRawBytes> result = InvalidLineFilter.SkipInvalidLines(lines);

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void SkipInvalidLines_ValidLines_ReturnsAllInOrder()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = [ToRawBytes("{\"a\":1}"), ToRawBytes("{\"b\":2}")];

        // Act
        IEnumerable<string> result = InvalidLineFilter.SkipInvalidLines(lines).Select(ToText);

        // Assert
        result.Should().Equal("{\"a\":1}", "{\"b\":2}");
    }

    [Fact]
    public void SkipInvalidLines_BlankLinesBetweenValidLines_ReturnsOnlyValidLinesInOrder()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines =
        [
            ToRawBytes("{\"a\":1}"),
            ToRawBytes(""),
            ToRawBytes("   "),
            ToRawBytes("\t"),
            ToRawBytes("{\"b\":2}"),
        ];

        // Act
        IEnumerable<string> result = InvalidLineFilter.SkipInvalidLines(lines).Select(ToText);

        // Assert
        result.Should().Equal("{\"a\":1}", "{\"b\":2}");
    }

    [Fact]
    public void SkipInvalidLines_LineWithLeadingAndTrailingWhitespaceAroundJson_IsKept()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = [ToRawBytes("  {\"a\":1} ")];

        // Act
        IEnumerable<string> result = InvalidLineFilter.SkipInvalidLines(lines).Select(ToText);

        // Assert
        result.Should().Equal("  {\"a\":1} ");
    }

    [Theory]
    [InlineData("{\"a\":1} garbage")]
    [InlineData("{\"a\":1,\"b\":")]
    public void SkipInvalidLines_MalformedLine_IsDropped(string line)
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = [ToRawBytes(line)];

        // Act
        IEnumerable<JsonRawBytes> result = InvalidLineFilter.SkipInvalidLines(lines);

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void SkipInvalidLines_InvalidUtf8InValueOrKey_IsDropped()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines =
        [
            new JsonRawBytes([.. "{\"a\":\""u8, 0xFF, .. "\"}"u8]),
            new JsonRawBytes([.. "{\"a"u8, 0xFF, .. "\":1}"u8]),
        ];

        // Act
        IEnumerable<JsonRawBytes> result = InvalidLineFilter.SkipInvalidLines(lines);

        // Assert
        result.Should().BeEmpty();
    }

    [Theory]
    [InlineData("12")]
    [InlineData("[1]")]
    [InlineData("{\"a\":1}\r")]
    public void SkipInvalidLines_SingleValueOfAnyKind_IsKept(string line)
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = [ToRawBytes(line)];

        // Act
        IEnumerable<string> result = InvalidLineFilter.SkipInvalidLines(lines).Select(ToText);

        // Assert
        result.Should().Equal(line);
    }

    [Fact]
    public void SkipInvalidLines_ThrowingSource_DefersEnumeration()
    {
        // Arrange
        IEnumerable<JsonRawBytes> lines = Enumerable.Range(0, 1)
            .Select(static _ => ThrowWhileEnumerating());

        // Act
        IEnumerable<JsonRawBytes> result = InvalidLineFilter.SkipInvalidLines(lines);
        Func<JsonRawBytes[]> enumerate = () => [.. result];

        // Assert
        enumerate.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void SkipInvalidLines_CancelledWithinAnInvalidRun_ThrowsBeforeReachingTheNextValidLine()
    {
        // Arrange
        using CancellationTokenSource cts = new();
        IEnumerable<JsonRawBytes> lines = CancelWithinInvalidRun(cts, ["{\"a\":2}"]);

        // Act
        Func<JsonRawBytes[]> enumerate = () => [.. InvalidLineFilter.SkipInvalidLines(lines, cts.Token)];

        // Assert
        enumerate.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void SkipInvalidLines_CancelledWithinAnInvalidTail_ThrowsInsteadOfEndingTheSequence()
    {
        // Arrange — no line follows the cancellation, so only the end-of-source check can see it
        using CancellationTokenSource cts = new();
        IEnumerable<JsonRawBytes> lines = CancelWithinInvalidRun(cts, []);

        // Act
        Func<JsonRawBytes[]> enumerate = () => [.. InvalidLineFilter.SkipInvalidLines(lines, cts.Token)];

        // Assert
        enumerate.Should().Throw<OperationCanceledException>();
    }

    // A valid line, then an invalid run during which the token is cancelled, then the rest.
    private static IEnumerable<JsonRawBytes> CancelWithinInvalidRun(CancellationTokenSource cts, string[] rest)
    {
        yield return ToRawBytes("{\"a\":1}");
        yield return ToRawBytes("{\"a\":");
        cts.Cancel();
        foreach (string line in rest)
        {
            yield return ToRawBytes(line);
        }
    }

    private static JsonRawBytes ToRawBytes(string value) => new(Encoding.UTF8.GetBytes(value));

    private static string ToText(JsonRawBytes value) => Encoding.UTF8.GetString(value.Span);

    private static JsonRawBytes ThrowWhileEnumerating() => throw new InvalidOperationException();
}

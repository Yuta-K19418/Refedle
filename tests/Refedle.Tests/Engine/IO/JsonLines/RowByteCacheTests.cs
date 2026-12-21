using System.Text;
using AwesomeAssertions;
using Refedle.Engine.IO.JsonLines;
using Refedle.TestHelpers.IO;

namespace Refedle.Tests.Engine.IO.JsonLines;

public sealed partial class RowByteCacheTests : IDisposable
{
    private readonly TempFile _testFile = TempFile.CreateEmpty(".tmp");
    private readonly RowIndexer _indexer;
    private bool _disposed;

    public RowByteCacheTests()
    {
        // Arrange

        // Create JSON Lines file for testing
        string[] lines =
        [
            "{\"id\":1,\"name\":\"Alice\"}",
            "{\"id\":2,\"name\":\"Bob\"}",
            "{\"id\":3,\"name\":\"Charlie\"}",
            "{\"id\":4,\"name\":\"David\"}",
            "{\"id\":5,\"name\":\"Eve\"}",
            "{\"id\":6,\"name\":\"Frank\"}",
            "{\"id\":7,\"name\":\"Grace\"}",
            "{\"id\":8,\"name\":\"Henry\"}",
            "{\"id\":9,\"name\":\"Ivy\"}",
            "{\"id\":10,\"name\":\"Jack\"}",
        ];

        File.WriteAllLines(_testFile.Path, lines);

        // Create RowIndexer and build index - MmapService is not used
        _indexer = new RowIndexer(_testFile.Path);
        _indexer.BuildIndex();
    }

    [Fact]
    public void GetRow_WithinCachedRange_ReturnsCachedBytes()
    {
        // Arrange
        using RowByteCache cache = new(_indexer, capacity: 5, prefetchWindow: 20);
        byte[] expectedLine2 = "{\"id\":2,\"name\":\"Bob\"}"u8.ToArray();

        // Act - Get line 2 (within cache)
        byte[] result1 = cache.GetRow(1).Bytes.ToArray();
        // Get again (cache hit)
        byte[] result2 = cache.GetRow(1).Bytes.ToArray();

        // Assert
        result1.Should().BeEquivalentTo(expectedLine2);
        result2.Should().BeEquivalentTo(expectedLine2);
    }

    [Fact]
    public void GetRow_OutsideCachedRange_UpdatesCacheWindow()
    {
        // Arrange
        using RowByteCache cache = new(_indexer, capacity: 5, prefetchWindow: 20);
        byte[] expectedLine1 = "{\"id\":1,\"name\":\"Alice\"}"u8.ToArray();
        byte[] expectedLine8 = "{\"id\":8,\"name\":\"Henry\"}"u8.ToArray();

        // Act - First access caches lines 0-4
        byte[] result1 = cache.GetRow(0).Bytes.ToArray();
        // Next access to line 7 updates cache window
        byte[] result2 = cache.GetRow(7).Bytes.ToArray();

        // Assert
        result1.Should().BeEquivalentTo(expectedLine1);
        result2.Should().BeEquivalentTo(expectedLine8);
    }

    [Fact]
    public void GetRow_FirstLineRequested_CachesFromBeginning()
    {
        // Arrange
        using RowByteCache cache = new(_indexer, capacity: 3, prefetchWindow: 20);
        byte[] expectedLine1 = "{\"id\":1,\"name\":\"Alice\"}"u8.ToArray();
        byte[] expectedLine2 = "{\"id\":2,\"name\":\"Bob\"}"u8.ToArray();
        byte[] expectedLine3 = "{\"id\":3,\"name\":\"Charlie\"}"u8.ToArray();

        // Act
        byte[] result1 = cache.GetRow(0).Bytes.ToArray();
        byte[] result2 = cache.GetRow(1).Bytes.ToArray();
        byte[] result3 = cache.GetRow(2).Bytes.ToArray();

        // Assert
        result1.Should().BeEquivalentTo(expectedLine1);
        result2.Should().BeEquivalentTo(expectedLine2);
        result3.Should().BeEquivalentTo(expectedLine3);
    }

    [Fact]
    public void GetRow_LastLineRequested_CachesToEnd()
    {
        // Arrange
        using RowByteCache cache = new(_indexer, capacity: 3, prefetchWindow: 20);
        long lastLineIndex = _indexer.TotalRows - 1;
        byte[] expectedLastLine = "{\"id\":10,\"name\":\"Jack\"}"u8.ToArray();

        // Act
        byte[] result = cache.GetRow(lastLineIndex).Bytes.ToArray();

        // Assert
        result.Should().BeEquivalentTo(expectedLastLine);
    }

    [Fact]
    public void Constructor_WithEmptyFile_ThrowsInvalidOperationException()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        File.WriteAllText(tempFile.Path, string.Empty);

        RowIndexer indexer = new(tempFile.Path);
        indexer.BuildIndex();

        // Act
        Action act = () =>
        {
            using RowByteCache cache = new(indexer, capacity: 200, prefetchWindow: 20);
        };

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    [InlineData(long.MinValue)]
    public void GetRow_NegativeIndex_ReturnsEmpty(long invalidIndex)
    {
        // Arrange
        using RowByteCache cache = new(_indexer, capacity: 200, prefetchWindow: 20);

        // Act
        TableRow result = cache.GetRow(invalidIndex);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Bytes.IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData(10)]
    [InlineData(11)]
    public void GetRow_IndexEqualToOrGreaterThanTotalLines_ReturnsEmpty(int overflowIndex)
    {
        // Arrange
        using RowByteCache cache = new(_indexer, capacity: 200, prefetchWindow: 20);

        // Act
        TableRow result = cache.GetRow(overflowIndex);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Bytes.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void GetRow_RequestedAtCacheCenter_ReturnsSameValue()
    {
        // Arrange
        using RowByteCache cache = new(_indexer, capacity: 5, prefetchWindow: 20);
        cache.GetRow(1); // prime the cache
        byte[] beforeAccess = cache.GetRow(1).Bytes.ToArray(); // baseline from cached value

        // Act
        byte[] afterAccess = cache.GetRow(1).Bytes.ToArray();

        // Assert
        afterAccess.Should().BeEquivalentTo(beforeAccess);
    }

    [Fact]
    public void GetRow_RequestedNearWindowEdge_ReturnsCorrectRows()
    {
        // Arrange
        using RowByteCache cache = new(_indexer, capacity: 5, prefetchWindow: 20);
        byte[] expectedLine4 = "{\"id\":4,\"name\":\"David\"}"u8.ToArray();
        byte[] expectedLine8 = "{\"id\":8,\"name\":\"Henry\"}"u8.ToArray();

        // First access sets cache window (lines 0-4)
        cache.GetRow(0);

        // Act - Access edge of cache window (line 4)
        byte[] result1 = cache.GetRow(3).Bytes.ToArray();
        // Access line outside cache (line 8)
        byte[] result2 = cache.GetRow(7).Bytes.ToArray();

        // Assert
        result1.Should().BeEquivalentTo(expectedLine4);
        result2.Should().BeEquivalentTo(expectedLine8);
    }

    [Fact]
    public void GetRow_WithCacheLargerThanTotalLines_ReturnsAllLines()
    {
        // Arrange
        int largeCapacity = 20; // Larger than total lines
        using RowByteCache cache = new(_indexer, capacity: largeCapacity, prefetchWindow: 20);

        // Act - Get first and last lines
        byte[] firstLine = cache.GetRow(0).Bytes.ToArray();
        byte[] lastLine = cache.GetRow(9).Bytes.ToArray();

        // Assert
        byte[] expectedFirst = "{\"id\":1,\"name\":\"Alice\"}"u8.ToArray();
        byte[] expectedLast = "{\"id\":10,\"name\":\"Jack\"}"u8.ToArray();

        firstLine.Should().BeEquivalentTo(expectedFirst);
        lastLine.Should().BeEquivalentTo(expectedLast);
    }

    [Fact]
    public void Dispose_AfterAccess_PreventsFurtherAccess()
    {
        // Arrange - row 0 is already in cache (cache-hit path) when Dispose is called;
        // verifies that the dispose guard fires before any cache lookup.
        using RowByteCache cache = new(_indexer, capacity: 200, prefetchWindow: 20);
        cache.GetRow(0);

        // Act
        cache.Dispose();
        Func<TableRow> act = () => cache.GetRow(0);

        // Assert
        act.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void GetRow_AfterDisposal_ThrowsObjectDisposedException()
    {
        // Arrange - cache is empty (cache-miss path) when GetRow is called after Dispose;
        // verifies that the dispose guard fires before any I/O attempt.
        using RowByteCache cache = new(_indexer, capacity: 200, prefetchWindow: 20);
        cache.Dispose();

        // Act
        Func<TableRow> act = () => cache.GetRow(0);

        // Assert
        act.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void GetRow_WithExactCacheSize_CachesExactly()
    {
        // Arrange
        int capacity = 5;
        using RowByteCache cache = new(_indexer, capacity: capacity, prefetchWindow: 20);

        // First access initializes cache (lines 0-4)
        cache.GetRow(0);

        // Act - Get last line within cache range
        byte[] result = cache.GetRow(4).Bytes.ToArray();

        // Assert
        byte[] expected = "{\"id\":5,\"name\":\"Eve\"}"u8.ToArray();
        result.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public void GetRow_WithMultipleWindowShifts_ReturnsCorrectRows()
    {
        // Arrange
        using RowByteCache cache = new(_indexer, capacity: 4, prefetchWindow: 20);
        cache.GetRow(0); // prime first window
        byte[] firstCached = cache.GetRow(2).Bytes.ToArray();

        // Act - shift window by accessing a row far outside the current cache
        cache.GetRow(8);
        byte[] newCached = cache.GetRow(7).Bytes.ToArray();

        // Assert
        byte[] expectedOld = "{\"id\":3,\"name\":\"Charlie\"}"u8.ToArray();
        byte[] expectedNew = "{\"id\":8,\"name\":\"Henry\"}"u8.ToArray();
        firstCached.Should().BeEquivalentTo(expectedOld);
        newCached.Should().BeEquivalentTo(expectedNew);
    }

    [Theory]
    [InlineData("{\"a\":1}", true)]
    [InlineData("{\"a\":1}  ", true)]
    [InlineData("{\"a\":1} garbage", false)]
    [InlineData("{\"a\":1,\"b\":", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("[1]", false)]
    [InlineData("12", false)]
    public void GetRow_ByLineContent_SetsIsValidAndKeepsBytes(string line, bool expected)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        File.WriteAllText(tempFile.Path, line + "\n");
        RowIndexer indexer = new(tempFile.Path);
        indexer.BuildIndex();
        using RowByteCache cache = new(indexer);

        // Act
        TableRow result = cache.GetRow(0);

        // Assert
        result.IsValid.Should().Be(expected);
        result.Bytes.ToArray().Should().Equal(Encoding.UTF8.GetBytes(line));
    }

    [Fact]
    public void GetRow_InvalidUtf8AndCrlfLines_RejectsOnlyTheInvalidUtf8()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        File.WriteAllBytes(
            tempFile.Path,
            [
                .. "{\"a\":\""u8, 0xFF, .. "\"}\n"u8,
                .. "{\"a"u8, 0xFF, .. "\":1}\n"u8,
                .. "{\"a\":1}\r\n"u8,
            ]);
        RowIndexer indexer = new(tempFile.Path);
        indexer.BuildIndex();
        using RowByteCache cache = new(indexer);

        // Act
        TableRow[] result = [cache.GetRow(0), cache.GetRow(1), cache.GetRow(2)];

        // Assert
        result.Select(static r => r.IsValid).Should().Equal(false, false, true);
        result[2].Bytes.ToArray().Should().Equal("{\"a\":1}"u8.ToArray());
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _testFile.Dispose();
            _disposed = true;
        }
    }
}

using System.Text.Json;
using AwesomeAssertions;
using Refedle.Engine.IO;
using Refedle.Engine.IO.JsonArray;

namespace Refedle.Tests.Engine.IO.JsonArray;

public sealed partial class RowIndexerTests
{
    private void WriteTestFileWithUtf8Bom(string content) =>
        File.WriteAllBytes(_testFilePath, [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(content)]);

    [Fact]
    public void BuildIndex_WithUtf8Bom_IndexesAllElementsWithPostBomCheckpoints()
    {
        // Arrange
        WriteTestFileWithUtf8Bom("[{\"a\":1},{\"a\":2},{\"a\":3}]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert — checkpoints stay absolute file offsets: BOM (3) + root '[' (1) = 4.
        indexer.TotalRows.Should().Be(3);
        indexer.GetCheckPoint(0).Should().Be((4L, 0));
    }

    [Fact]
    public void BuildIndex_WithUtf8Bom_ReportsBytesReadMatchingFileSize()
    {
        // Arrange
        WriteTestFileWithUtf8Bom("[{\"a\":1},{\"a\":2}]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.BytesRead.Should().Be(new FileInfo(_testFilePath).Length);
    }

    [Fact]
    public void BuildIndex_WithOnlyUtf8Bom_ReportsBytesReadMatchingFileSize()
    {
        // Arrange
        WriteTestFileWithUtf8Bom(string.Empty);
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.BytesRead.Should().Be(new FileInfo(_testFilePath).Length);
    }

    [Fact]
    public void BuildIndex_WithOnlyUtf8Bom_ReturnsZeroTotalRows()
    {
        // Arrange — a BOM-only file has no JSON content to index.
        WriteTestFileWithUtf8Bom(string.Empty);
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.TotalRows.Should().Be(0);
    }

    [Fact]
    public void BuildIndex_WithEmptyArray_ReturnsZeroTotalRows()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.TotalRows.Should().Be(0);
    }

    [Fact]
    public void BuildIndex_WithEmptyArray_FiresBuildIndexCompleted()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[]");
        RowIndexer indexer = new(_testFilePath);
        bool buildIndexCompletedFired = false;
        indexer.BuildIndexCompleted += () => buildIndexCompletedFired = true;

        // Act
        indexer.BuildIndex();

        // Assert
        buildIndexCompletedFired.Should().BeTrue();
    }

    [Fact]
    public void BuildIndex_WithSinglePrimitive_ReturnsOneElement()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[42]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.TotalRows.Should().Be(1);
    }

    [Fact]
    public void BuildIndex_WithSingleObject_ReturnsOneElement()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{\"a\":1}]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.TotalRows.Should().Be(1);
    }

    [Fact]
    public void BuildIndex_WithLeadingWhitespace_ReturnsCorrectTotalRows()
    {
        // Arrange — 2-byte leading whitespace before '['
        File.WriteAllText(_testFilePath, "  [{\"a\":1}]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.TotalRows.Should().Be(1);
    }

    [Fact]
    public void BuildIndex_WithMixedTypes_IndexesAllElements()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{}, [], 1, \"s\", null, true]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.TotalRows.Should().Be(6);
    }

    [Fact]
    public void BuildIndex_WithDeeplyNestedObject_IndexesCorrectly()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{\"a\":{\"b\":{\"c\":1}}}]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.TotalRows.Should().Be(1);
    }

    [Fact]
    public void BuildIndex_With1001Elements_IndexesAllElements()
    {
        // Arrange
        IEnumerable<string> elements = Enumerable.Range(0, 1001).Select(i => $"{{\"id\":{i}}}");
        File.WriteAllText(_testFilePath, $"[{string.Join(",", elements)}]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.TotalRows.Should().Be(1001);
    }

    [Fact]
    public void BuildIndex_With1001Elements_FirstCheckpointReachedFiresOnce()
    {
        // Arrange
        IEnumerable<string> elements = Enumerable.Range(0, 1001).Select(i => $"{{\"id\":{i}}}");
        File.WriteAllText(_testFilePath, $"[{string.Join(",", elements)}]");
        RowIndexer indexer = new(_testFilePath);
        int fireCount = 0;
        indexer.FirstCheckpointReached += () => Interlocked.Increment(ref fireCount);

        // Act
        indexer.BuildIndex();

        // Assert
        fireCount.Should().Be(1);
    }

    [Fact]
    public void BuildIndex_StructuredElementSpansBuffer_IndexesCorrectly()
    {
        // Arrange — object with many small fields so the total exceeds 1 MB
        // without any single JSON string token exceeding the buffer
        string fields = string.Join(",", Enumerable.Range(0, 90_000).Select(i => $"\"f{i}\":{i}"));
        File.WriteAllText(_testFilePath, $"[{{{fields}}}]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.TotalRows.Should().Be(1);
    }

    [Fact]
    public void BuildIndex_StringValueExceedsBufferSize_ThrowsNotSupportedException()
    {
        // Arrange — string value larger than 1 MB buffer
        string oversizedString = new('a', 1024 * 1024 + 1);
        File.WriteAllText(_testFilePath, $"[\"{oversizedString}\"]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        Action act = () => indexer.BuildIndex();

        // Assert
        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public async Task BuildIndex_WhenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        using CancellationTokenSource cts = new();
        // Use enough elements to exceed 1 MB buffer to ensure multiple outer loop iterations
        IEnumerable<string> elements = Enumerable.Range(0, 100_000).Select(i => $"{{\"id\":{i}}}");
        File.WriteAllText(_testFilePath, $"[{string.Join(",", elements)}]");
        RowIndexer indexer = new(_testFilePath);
        indexer.ProgressChanged += (_, _) => cts.Cancel();

        // Act
        Task task = Task.Run(() => indexer.BuildIndex(cts.Token));

        // Assert
        Func<Task> act = () => task;
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task BuildIndex_WhenCancelled_BuildIndexCompletedStillFires()
    {
        // Arrange
        using CancellationTokenSource cts = new();
        IEnumerable<string> elements = Enumerable.Range(0, 100_000).Select(i => $"{{\"id\":{i}}}");
        File.WriteAllText(_testFilePath, $"[{string.Join(",", elements)}]");
        RowIndexer indexer = new(_testFilePath);
        bool buildIndexCompletedFired = false;
        indexer.BuildIndexCompleted += () => buildIndexCompletedFired = true;
        indexer.ProgressChanged += (_, _) => cts.Cancel();

        // Act
        Task task = Task.Run(() => indexer.BuildIndex(cts.Token));

        // Assert
        Func<Task> act = () => task;
        await act.Should().ThrowAsync<OperationCanceledException>();
        buildIndexCompletedFired.Should().BeTrue();
    }

    [Fact]
    public void BuildIndex_LessThanCheckpointInterval_FiresFirstCheckpointReached()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{\"a\":1},{\"b\":2},{\"c\":3}]");
        RowIndexer indexer = new(_testFilePath);
        bool firstCheckpointFired = false;
        indexer.FirstCheckpointReached += () => firstCheckpointFired = true;

        // Act
        indexer.BuildIndex();

        // Assert
        firstCheckpointFired.Should().BeTrue();
    }

    [Fact]
    public void BuildIndex_RaisesFirstCheckpointReached_WithEmptyArray()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[]");
        RowIndexer indexer = new(_testFilePath);
        bool firstCheckpointFired = false;
        indexer.FirstCheckpointReached += () => firstCheckpointFired = true;

        // Act
        indexer.BuildIndex();

        // Assert
        firstCheckpointFired.Should().BeTrue();
    }

    [Fact]
    public async Task BuildIndex_RaisesFirstCheckpointReached_WhenCancelledBeforeCheckpoint()
    {
        // Arrange
        using CancellationTokenSource cts = new();
        IEnumerable<string> elements = Enumerable.Range(0, 10).Select(i => $"{{\"id\":{i}}}");
        File.WriteAllText(_testFilePath, $"[{string.Join(",", elements)}]");
        RowIndexer indexer = new(_testFilePath);
        bool firstCheckpointFired = false;
        indexer.FirstCheckpointReached += () => firstCheckpointFired = true;
        cts.Cancel();

        // Act
        Task task = Task.Run(() => indexer.BuildIndex(cts.Token));

        // Assert
        Func<Task> act = () => task;
        await act.Should().ThrowAsync<OperationCanceledException>();
        firstCheckpointFired.Should().BeTrue();
    }

    [Fact]
    public void BuildIndex_WithMultipleCheckpoints_RaisesProgressChangedAtLeastOnce()
    {
        // Arrange
        IEnumerable<string> elements = Enumerable.Range(0, 2500).Select(i => $"{{\"id\":{i}}}");
        File.WriteAllText(_testFilePath, $"[{string.Join(",", elements)}]");
        RowIndexer indexer = new(_testFilePath);
        int progressCount = 0;
        indexer.ProgressChanged += (_, _) => Interlocked.Increment(ref progressCount);

        // Act
        indexer.BuildIndex();

        // Assert
        progressCount.Should().BeGreaterThan(0);
    }

    [Fact]
    public void BuildIndex_RaisesBuildIndexCompleted_AfterCompletion()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{\"id\":1},{\"id\":2}]");
        RowIndexer indexer = new(_testFilePath);
        bool buildIndexCompletedFired = false;
        indexer.BuildIndexCompleted += () => buildIndexCompletedFired = true;

        // Act
        indexer.BuildIndex();

        // Assert
        buildIndexCompletedFired.Should().BeTrue();
    }

    [Fact]
    public void BuildIndex_BytesRead_IncreasesMonotonically()
    {
        // Arrange
        IEnumerable<string> elements = Enumerable.Range(0, 300_000).Select(i => $"{{\"id\":{i}}}");
        File.WriteAllText(_testFilePath, $"[{string.Join(",", elements)}]");
        RowIndexer indexer = new(_testFilePath);
        List<long> progressEvents = [];
        indexer.ProgressChanged += (bytesRead, _) => progressEvents.Add(bytesRead);

        // Act
        indexer.BuildIndex();

        // Assert
        progressEvents.Should().HaveCountGreaterThanOrEqualTo(2);
        progressEvents.Should().BeInAscendingOrder();
        indexer.BytesRead.Should().BeGreaterThan(0);
    }

    [Fact]
    public void BuildIndex_FileSize_MatchesActualFileLength()
    {
        // Arrange
        string content = "[{\"id\":1},{\"id\":2},{\"id\":3}]";
        File.WriteAllText(_testFilePath, content);
        long expectedFileSize = new FileInfo(_testFilePath).Length;
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.FileSize.Should().Be(expectedFileSize);
    }

    [Fact]
    public void BuildIndex_WhenFileDoesNotExist_RecordsIndexingFailure()
    {
        // Arrange — _testFilePath is never created, so BuildIndex fails on FileInfo.Length
        RowIndexer indexer = new(_testFilePath);

        // Act
        Action act = () => indexer.BuildIndex();

        // Assert
        FileNotFoundException thrown = act.Should().Throw<FileNotFoundException>().Which;
        indexer.IsIndexingCompleted.Should().BeTrue();
        indexer.IndexingStatus.Should().BeOfType<IndexingFailed>().Which.Reason.Should().BeSameAs(thrown);
    }

    [Fact]
    public void BuildIndex_WhenFileDoesNotExist_RecordsFailureBeforeRaisingNotifications()
    {
        // Arrange — _testFilePath is never created, so BuildIndex fails on FileInfo.Length
        RowIndexer indexer = new(_testFilePath);
        IndexingStatus? statusAtFirstCheckpoint = null;
        IndexingStatus? statusAtBuildIndexCompleted = null;
        bool? completedAtFirstCheckpoint = null;
        bool? completedAtBuildIndexCompleted = null;
        indexer.FirstCheckpointReached += () =>
        {
            statusAtFirstCheckpoint = indexer.IndexingStatus;
            completedAtFirstCheckpoint = indexer.IsIndexingCompleted;
        };
        indexer.BuildIndexCompleted += () =>
        {
            statusAtBuildIndexCompleted = indexer.IndexingStatus;
            completedAtBuildIndexCompleted = indexer.IsIndexingCompleted;
        };

        // Act
        Action act = () => indexer.BuildIndex();

        // Assert
        act.Should().Throw<FileNotFoundException>();
        statusAtFirstCheckpoint.Should().BeOfType<IndexingFailed>().Which.Reason.Should().BeOfType<FileNotFoundException>();
        statusAtBuildIndexCompleted.Should().BeOfType<IndexingFailed>().Which.Reason.Should().BeOfType<FileNotFoundException>();
        completedAtFirstCheckpoint.Should().BeTrue();
        completedAtBuildIndexCompleted.Should().BeTrue();
    }

    [Fact]
    public void BuildIndex_WhenCancelled_ReportsIndexingSucceeded()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{\"a\":1}]");
        using CancellationTokenSource cts = new();
        cts.Cancel();
        RowIndexer indexer = new(_testFilePath);

        // Act
        Action act = () => indexer.BuildIndex(cts.Token);

        // Assert
        act.Should().Throw<OperationCanceledException>();
        indexer.IsIndexingCompleted.Should().BeTrue();
        indexer.IndexingStatus.Should().BeOfType<IndexingSucceeded>();
    }

    [Fact]
    public void BuildIndex_WhenSucceeded_ReportsIndexingSucceeded()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{\"a\":1}]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        indexer.BuildIndex();

        // Assert
        indexer.IsIndexingCompleted.Should().BeTrue();
        indexer.IndexingStatus.Should().BeOfType<IndexingSucceeded>();
    }

    [Fact]
    public void BuildIndex_WithMalformedJson_RecordsIndexingFailure()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{\"a\":1},}");
        RowIndexer indexer = new(_testFilePath);

        // Act
        Action act = () => indexer.BuildIndex();

        // Assert
        // The reader throws a JsonException-derived internal type, so match by the base type
        JsonException thrown = act.Should().Throw<JsonException>().Which;
        indexer.IndexingStatus.Should().BeOfType<IndexingFailed>().Which.Reason.Should().BeSameAs(thrown);
    }

    [Fact]
    public void IndexingStatus_BeforeBuildIndex_IsRunning()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{\"a\":1}]");
        RowIndexer indexer = new(_testFilePath);

        // Act
        IndexingStatus status = indexer.IndexingStatus;
        bool isIndexingCompleted = indexer.IsIndexingCompleted;

        // Assert
        status.Should().BeOfType<IndexingRunning>();
        isIndexingCompleted.Should().BeFalse();
    }

    [Fact]
    public void BuildIndex_WhenSucceeded_ReportsSucceededBeforeRaisingNotifications()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{\"a\":1}]");
        RowIndexer indexer = new(_testFilePath);
        IndexingStatus? statusAtFirstCheckpoint = null;
        IndexingStatus? statusAtBuildIndexCompleted = null;
        indexer.FirstCheckpointReached += () => statusAtFirstCheckpoint = indexer.IndexingStatus;
        indexer.BuildIndexCompleted += () => statusAtBuildIndexCompleted = indexer.IndexingStatus;

        // Act
        indexer.BuildIndex();

        // Assert
        statusAtFirstCheckpoint.Should().BeOfType<IndexingSucceeded>();
        statusAtBuildIndexCompleted.Should().BeOfType<IndexingSucceeded>();
    }

    [Fact]
    public void BuildIndex_WhenCancelled_ReportsSucceededBeforeRaisingNotifications()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{\"a\":1}]");
        RowIndexer indexer = new(_testFilePath);
        using CancellationTokenSource cts = new();
        cts.Cancel();
        IndexingStatus? statusAtFirstCheckpoint = null;
        IndexingStatus? statusAtBuildIndexCompleted = null;
        indexer.FirstCheckpointReached += () => statusAtFirstCheckpoint = indexer.IndexingStatus;
        indexer.BuildIndexCompleted += () => statusAtBuildIndexCompleted = indexer.IndexingStatus;

        // Act
        Action act = () => indexer.BuildIndex(cts.Token);

        // Assert
        act.Should().Throw<OperationCanceledException>();
        statusAtFirstCheckpoint.Should().BeOfType<IndexingSucceeded>();
        statusAtBuildIndexCompleted.Should().BeOfType<IndexingSucceeded>();
    }

    [Fact]
    public void BuildIndex_AtFirstCheckpointDuringBuild_ReportsRunning()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[" + string.Join(",", Enumerable.Range(0, 1500).Select(_ => "{\"a\":1}")) + "]");
        RowIndexer indexer = new(_testFilePath);
        IndexingStatus? statusAtFirstCheckpoint = null;
        bool? completedAtFirstCheckpoint = null;
        indexer.FirstCheckpointReached += () =>
        {
            statusAtFirstCheckpoint = indexer.IndexingStatus;
            completedAtFirstCheckpoint = indexer.IsIndexingCompleted;
        };

        // Act
        indexer.BuildIndex();

        // Assert
        statusAtFirstCheckpoint.Should().BeOfType<IndexingRunning>();
        completedAtFirstCheckpoint.Should().BeFalse();
        indexer.IndexingStatus.Should().BeOfType<IndexingSucceeded>();
    }

    [Fact]
    public void BuildIndex_WhenFirstCheckpointSubscriberThrows_StillRaisesBuildIndexCompleted()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "[{\"a\":1}]");
        RowIndexer indexer = new(_testFilePath);
        InvalidOperationException subscriberFailure = new("boom");
        bool completed = false;
        indexer.FirstCheckpointReached += () => throw subscriberFailure;
        indexer.BuildIndexCompleted += () => completed = true;

        // Act
        Exception? thrown = Record.Exception(() => indexer.BuildIndex());

        // Assert
        thrown.Should().BeSameAs(subscriberFailure);
        indexer.IndexingStatus.Should().BeOfType<IndexingSucceeded>();
        indexer.IsIndexingCompleted.Should().BeTrue();
        completed.Should().BeTrue();
    }
}

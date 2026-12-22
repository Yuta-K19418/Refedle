using AwesomeAssertions;
using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.IO.Factories;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;

namespace Refedle.Tests.App.Cli.IO.Factories;

public sealed class JsonArrayRecordReaderFactoryTests : IDisposable
{
    private readonly string _testDir;

    public JsonArrayRecordReaderFactoryTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(_testDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            Directory.Delete(_testDir, recursive: true);
        }
    }

    [Fact]
    public async Task CreateAsync_WithNullKeyPath_ThrowsInvalidOperationException()
    {
        // Arrange — null cannot reach the factory: DrillDownRecipeValidator rejects it upstream.
        string inputFile = CreateTestFile("input.json", """[{"orders":[{"id":1}]}]""");
        JsonArrayRecordReaderFactory factory = new();

        // Act
        Func<Task<FullAggregationRecordReader<JsonArrayBatchSourceReader>>> act = async () => await factory.CreateAsync(
            inputFile, drillDownKeyPath: null, ["id"], BuildOutputSchema("id"), new TestAppLogger(), new IssueCollector(), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task CreateAsync_WithEmptyKeyPath_ReturnsReaderOverWholeRows()
    {
        // Arrange — an empty path is valid: each top-level row is itself the leaf record.
        string inputFile = CreateTestFile("input.json", """[{"id":1},{"id":2}]""");
        JsonArrayRecordReaderFactory factory = new();

        // Act
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await factory.CreateAsync(
            inputFile, drillDownKeyPath: [], ["id"], BuildOutputSchema("id"), new TestAppLogger(), new IssueCollector(), CancellationToken.None);

        // Assert
        (await reader.MoveNextAsync(default)).Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("1");
        (await reader.MoveNextAsync(default)).Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("2");
        (await reader.MoveNextAsync(default)).Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_WithValidKeyPath_ReturnsReaderOverDrilledDownRecords()
    {
        // Arrange
        string inputFile = CreateTestFile(
            "input.json", """[{"orders":[{"id":1,"item":"a"}]},{"orders":[{"id":2,"item":"b"}]}]""");
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];
        JsonArrayRecordReaderFactory factory = new();

        // Act
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await factory.CreateAsync(
            inputFile, keyPath, ["id", "item"], BuildOutputSchema("id", "item"), new TestAppLogger(), new IssueCollector(), CancellationToken.None);

        // Assert
        (await reader.MoveNextAsync(default)).Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("1");
        reader.GetCellData(1).Value.ToString().Should().Be("a");
        (await reader.MoveNextAsync(default)).Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("2");
        (await reader.MoveNextAsync(default)).Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_WithPathAbsentInEveryRow_ReturnsReaderThatYieldsNoRecords()
    {
        // Arrange — the factory does no schema resolution, so a non-matching path is not an error;
        // the traverser simply skips every row and the reader yields nothing.
        string inputFile = CreateTestFile("input.json", """[{"other":1},{"other":2}]""");
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];
        JsonArrayRecordReaderFactory factory = new();

        // Act
        using FullAggregationRecordReader<JsonArrayBatchSourceReader> reader = await factory.CreateAsync(
            inputFile, keyPath, ["id"], BuildOutputSchema("id"), new TestAppLogger(), new IssueCollector(), CancellationToken.None);

        // Assert
        (await reader.MoveNextAsync(default)).Should().BeFalse();
    }

    private static BatchOutputSchema BuildOutputSchema(params string[] columnNames) =>
        new([.. columnNames.Select(name => new BatchOutputColumn(name, name))], []);

    private string CreateTestFile(string fileName, string content)
    {
        string filePath = Path.Combine(_testDir, fileName);
        File.WriteAllText(filePath, content);
        return filePath;
    }
}

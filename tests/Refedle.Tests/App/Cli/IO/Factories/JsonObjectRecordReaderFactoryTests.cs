using AwesomeAssertions;
using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.IO.Factories;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;

namespace Refedle.Tests.App.Cli.IO.Factories;

public sealed class JsonObjectRecordReaderFactoryTests : IDisposable
{
    private readonly string _testDir;

    public JsonObjectRecordReaderFactoryTests()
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
        // Arrange
        string inputFile = CreateTestFile("input.json", """{"orders":[{"id":1}]}""");
        JsonObjectRecordReaderFactory factory = new();

        // Act
        Func<Task<JsonObjectRecordReader>> act = async () => await factory.CreateAsync(inputFile, drillDownKeyPath: null, ["id"], BuildOutputSchema(), new TestAppLogger(), new IssueCollector(), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task CreateAsync_WithEmptyKeyPath_ThrowsInvalidOperationException()
    {
        // Arrange
        string inputFile = CreateTestFile("input.json", """{"orders":[{"id":1}]}""");
        JsonObjectRecordReaderFactory factory = new();

        // Act
        Func<Task<JsonObjectRecordReader>> act = async () => await factory.CreateAsync(inputFile, drillDownKeyPath: [], ["id"], BuildOutputSchema(), new TestAppLogger(), new IssueCollector(), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task CreateAsync_WithUnresolvableKeyPath_ThrowsInvalidOperationException()
    {
        // Arrange
        string inputFile = CreateTestFile("input.json", """{"orders":[{"id":1}]}""");
        KeyPathSegment[] keyPath = [new("missing", KeyPathSegmentKind.Key)];
        JsonObjectRecordReaderFactory factory = new();

        // Act
        Func<Task<JsonObjectRecordReader>> act = async () => await factory.CreateAsync(inputFile, keyPath, ["id"], BuildOutputSchema(), new TestAppLogger(), new IssueCollector(), CancellationToken.None);

        // Assert — the underlying resolver's error message is surfaced as-is.
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*\"missing\" was not found*");
    }

    [Fact]
    public async Task CreateAsync_WhenNodeIsNotArray_ThrowsInvalidOperationException()
    {
        // Arrange — the KeyPath resolves, but to an object rather than an array of rows.
        string inputFile = CreateTestFile("input.json", """{"meta":{"version":1}}""");
        KeyPathSegment[] keyPath = [new("meta", KeyPathSegmentKind.Key)];
        JsonObjectRecordReaderFactory factory = new();

        // Act
        Func<Task<JsonObjectRecordReader>> act = async () => await factory.CreateAsync(inputFile, keyPath, ["version"], BuildOutputSchema(), new TestAppLogger(), new IssueCollector(), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Node is not a JSON Array.");
    }

    [Fact]
    public async Task CreateAsync_WithUtf8BomPrefixedInput_ReturnsReaderOverResolvedRows()
    {
        // Arrange — a UTF-8 BOM at the start of the file must not break KeyPath resolution.
        string inputFile = Path.Combine(_testDir, "input.json");
        File.WriteAllBytes(
            inputFile,
            [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("""{"orders":[{"id":1,"item":"a"},{"id":2,"item":"b"}]}""")]);
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];
        JsonObjectRecordReaderFactory factory = new();

        // Act
        using JsonObjectRecordReader reader = await factory.CreateAsync(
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
    public async Task CreateAsync_WithValidKeyPath_ReturnsReaderOverResolvedRows()
    {
        // Arrange
        string inputFile = CreateTestFile("input.json", """{"orders":[{"id":1,"item":"a"},{"id":2,"item":"b"}]}""");
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];
        JsonObjectRecordReaderFactory factory = new();

        // Act
        using JsonObjectRecordReader reader = await factory.CreateAsync(
            inputFile, keyPath, ["id", "item"], BuildOutputSchema("id", "item"), new TestAppLogger(), new IssueCollector(), CancellationToken.None);

        // Assert
        (await reader.MoveNextAsync(default)).Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("1");
        reader.GetCellData(1).Value.ToString().Should().Be("a");
        (await reader.MoveNextAsync(default)).Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("2");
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

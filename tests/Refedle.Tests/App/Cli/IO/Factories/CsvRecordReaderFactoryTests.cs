using AwesomeAssertions;
using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.IO.Csv;
using Refedle.App.Cli.IO.Factories;
using Refedle.Engine;

namespace Refedle.Tests.App.Cli.IO.Factories;

public sealed class CsvRecordReaderFactoryTests : IDisposable
{
    private readonly string _testDir;

    public CsvRecordReaderFactoryTests()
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
    public async Task CreateAsync_WithQuotedCell_ReturnsValueWithoutQuotes()
    {
        // Arrange
        string inputFile = Path.Combine(_testDir, "input.csv");
        // Header: id,name
        string headerLine = "id,name";
        // Data: 1,"say ""hi"""
        string dataLine = "1,\"say \"\"hi\"\"\"";
        string[] lines = [headerLine, dataLine];
        string csvContent = string.Join("\n", lines) + "\n";
        await File.WriteAllTextAsync(inputFile, csvContent);
        CsvRecordReaderFactory factory = new();
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("name", "name")], []);

        // Act
        using CsvRecordReader reader = await factory.CreateAsync(
            inputFile, drillDownKeyPath: null, ["id", "name"], outputSchema, new TestAppLogger(), new IssueCollector(), CancellationToken.None);

        // Assert
        // Expected: say "hi"
        (await reader.MoveNextAsync(default)).Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("say \"hi\"");
    }

    [Fact]
    public async Task CreateAsync_WithBlankHeader_ReturnsValueByResolvedColumnName()
    {
        // Arrange
        string inputFile = Path.Combine(_testDir, "input.csv");
        string csvContent = ",a\n1,2\n";
        await File.WriteAllTextAsync(inputFile, csvContent);
        CsvRecordReaderFactory factory = new();
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("Column1", "Column1")], []);

        // Act
        using CsvRecordReader reader = await factory.CreateAsync(
            inputFile, drillDownKeyPath: null, ["Column1", "a"], outputSchema, new TestAppLogger(), new IssueCollector(), CancellationToken.None);

        // Assert
        (await reader.MoveNextAsync(default)).Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("1");
    }
}

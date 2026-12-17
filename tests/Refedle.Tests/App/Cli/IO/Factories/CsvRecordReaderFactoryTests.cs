using AwesomeAssertions;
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
            inputFile, drillDownKeyPath: null, ["id", "name"], outputSchema, new TestAppLogger(), CancellationToken.None);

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
            inputFile, drillDownKeyPath: null, ["Column1", "a"], outputSchema, new TestAppLogger(), CancellationToken.None);

        // Assert
        (await reader.MoveNextAsync(default)).Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("1");
    }

    [Fact]
    public async Task CreateAsync_WithBlankHeaderCells_FirstMoveNextReturnsFirstDataRow()
    {
        // Arrange
        string inputFile = Path.Combine(_testDir, "input.csv");
        await File.WriteAllTextAsync(inputFile, ",,a\n1,2,3\n");
        CsvRecordReaderFactory factory = new();
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("Column1", "Column1")], []);

        // Act
        using CsvRecordReader reader = await factory.CreateAsync(
            inputFile, drillDownKeyPath: null, ["Column1", "Column2", "a"], outputSchema, new TestAppLogger(), CancellationToken.None);

        // Assert
        (await reader.MoveNextAsync(default)).Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("1");
        (await reader.MoveNextAsync(default)).Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_WithHeaderOnlyFile_FirstMoveNextReturnsFalse()
    {
        // Arrange
        string inputFile = Path.Combine(_testDir, "input.csv");
        await File.WriteAllTextAsync(inputFile, "a,b\n");
        CsvRecordReaderFactory factory = new();
        BatchOutputSchema outputSchema = new([], []);

        // Act
        using CsvRecordReader reader = await factory.CreateAsync(
            inputFile, drillDownKeyPath: null, ["a", "b"], outputSchema, new TestAppLogger(), CancellationToken.None);

        // Assert
        (await reader.MoveNextAsync(default)).Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_WithEmptyFile_FirstMoveNextReturnsFalse()
    {
        // Arrange
        string inputFile = Path.Combine(_testDir, "input.csv");
        await File.WriteAllTextAsync(inputFile, string.Empty);
        CsvRecordReaderFactory factory = new();
        BatchOutputSchema outputSchema = new([], []);

        // Act
        using CsvRecordReader reader = await factory.CreateAsync(
            inputFile, drillDownKeyPath: null, [], outputSchema, new TestAppLogger(), CancellationToken.None);

        // Assert
        (await reader.MoveNextAsync(default)).Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_WithQuotedNewlineInHeader_FirstMoveNextReturnsFirstDataRow()
    {
        // Arrange - The header cell "a\nb" contains a quoted newline; the header skip
        // must consume the whole record, leaving the reader on the first data row
        string inputFile = Path.Combine(_testDir, "input.csv");
        await File.WriteAllTextAsync(inputFile, "\"a\nb\",c\n1,2\n");
        CsvRecordReaderFactory factory = new();
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("c", "c")], []);

        // Act
        using CsvRecordReader reader = await factory.CreateAsync(
            inputFile, drillDownKeyPath: null, ["a\nb", "c"], outputSchema, new TestAppLogger(), CancellationToken.None);

        // Assert
        (await reader.MoveNextAsync(default)).Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("2");
        (await reader.MoveNextAsync(default)).Should().BeFalse();
    }
}

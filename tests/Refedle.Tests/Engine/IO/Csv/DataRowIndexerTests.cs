using AwesomeAssertions;
using Refedle.Engine.IO.Csv;

namespace Refedle.Tests.Engine.IO.Csv;

public sealed partial class DataRowIndexerTests : IDisposable
{
    private readonly string _testFilePath;

    public DataRowIndexerTests()
    {
        _testFilePath = Path.Combine(Path.GetTempPath(), $"csvRowIndexer_{Guid.NewGuid()}.csv");
    }

    public void Dispose()
    {
        if (File.Exists(_testFilePath))
        {
            File.Delete(_testFilePath);
        }
    }

    [Fact]
    public void Constructor_WithNullFilePath_ThrowsArgumentException()
    {
        // Arrange

        // Act
        Func<DataRowIndexer> act = () => new DataRowIndexer(filePath: null!);

        // Assert
        act.Should()
            .Throw<ArgumentException>()
            .WithMessage("Value cannot be null.*")
            .WithParameterName("filePath");
    }

    [Fact]
    public void Constructor_WithEmptyFilePath_ThrowsArgumentException()
    {
        // Arrange

        // Act
        Func<DataRowIndexer> act = () => new DataRowIndexer(string.Empty);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_WithWhitespaceFilePath_ThrowsArgumentException()
    {
        // Arrange

        // Act
        Func<DataRowIndexer> act = () => new DataRowIndexer("   ");

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void TotalRows_BeforeBuildIndex_ReturnsZero()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "col1,col2\nval1,val2");
        DataRowIndexer indexer = new(_testFilePath);

        // Act
        long totalRows = indexer.TotalRows;

        // Assert
        totalRows.Should().Be(0);
    }

    [Fact]
    public void Constructor_WithNonExistentFile_DoesNotThrow()
    {
        // Arrange
        string nonExistentPath = Path.Combine(Path.GetTempPath(), $"nonexistent_{Guid.NewGuid()}.csv");

        // Act
        DataRowIndexer indexer = new(nonExistentPath);

        // Assert (constructor should not throw for non-existent file)
        indexer.FilePath.Should().Be(nonExistentPath);
        indexer.TotalRows.Should().Be(0);
    }
}

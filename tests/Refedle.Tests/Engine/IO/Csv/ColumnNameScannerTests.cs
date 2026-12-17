using AwesomeAssertions;
using Refedle.Engine.IO.Csv;

namespace Refedle.Tests.Engine.IO.Csv;

public sealed class ColumnNameScannerTests : IDisposable
{
    private readonly string _testFilePath;

    public ColumnNameScannerTests()
    {
        _testFilePath = Path.Combine(Path.GetTempPath(), $"columnNameScanner_{Guid.NewGuid()}.csv");
    }

    public void Dispose()
    {
        if (File.Exists(_testFilePath))
        {
            File.Delete(_testFilePath);
        }
    }

    [Fact]
    public void ScanColumnNames_WithNormalHeader_ReturnsNamesInOrder()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "name,age,city\nAlice,30,NYC");

        // Act
        IReadOnlyList<string> names = ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        names.Should().Equal(["name", "age", "city"]);
    }

    [Fact]
    public void ScanColumnNames_WithUtf8Bom_ReturnsNamesWithoutBomInFirstColumn()
    {
        // Arrange — the Sep reader strips a UTF-8 BOM; it must not leak into the first name.
        File.WriteAllBytes(_testFilePath, [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("name,age\nAlice,30")]);

        // Act
        IReadOnlyList<string> names = ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        names.Should().Equal(["name", "age"]);
    }

    [Fact]
    public void ScanColumnNames_WithHeaderOnlyFile_ReturnsNamesWithoutReadingDataRows()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "name,age\n");

        // Act
        IReadOnlyList<string> names = ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        names.Should().Equal(["name", "age"]);
    }

    [Theory]
    [InlineData("name,,age")]  // empty header cell
    [InlineData("name, ,age")] // whitespace-only header cell
    public void ScanColumnNames_WithBlankHeaderCell_AutoNamesColumn(string header)
    {
        // Arrange
        File.WriteAllText(_testFilePath, $"{header}\nAlice,30,NYC");

        // Act
        IReadOnlyList<string> names = ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        names.Should().Equal(["name", "Column2", "age"]);
    }

    [Fact]
    public void ScanColumnNames_WithDuplicateHeaderNames_ThrowsInvalidOperationException()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "name,age,name\nAlice,30,NYC");

        // Act
        Action act = () => ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*'name'*");
    }

    [Fact]
    public void ScanColumnNames_WithAutoNamedCollisionWithExplicitName_ThrowsInvalidOperationException()
    {
        // Arrange — the blank cell at index 1 auto-names to "Column2", colliding with the
        // explicit "Column2" header at index 0; auto-naming and explicit names share the
        // same uniqueness check.
        File.WriteAllText(_testFilePath, "Column2,,age\nAlice,30,NYC");

        // Act
        Action act = () => ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*'Column2'*");
    }

    [Fact]
    public void ScanColumnNames_WithQuotedHeaderCell_ReturnsNameWithoutQuotes()
    {
        // Arrange
        // Header: "say ""hi""",other
        string headerLine = "\"say \"\"hi\"\"\",other";
        // Data: v1,v2
        string dataLine = "v1,v2";
        string[] lines = [headerLine, dataLine];
        string csvContent = string.Join("\n", lines);
        File.WriteAllText(_testFilePath, csvContent);

        // Act
        IReadOnlyList<string> names = ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        // Expected: say "hi", other
        names.Should().Equal(["say \"hi\"", "other"]);
    }

    [Fact]
    public void ScanColumnNames_WithTwoBlankHeaderCells_AutoNamesEachColumn()
    {
        // Arrange
        File.WriteAllText(_testFilePath, ",,a\n1,2,3");

        // Act
        IReadOnlyList<string> names = ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        names.Should().Equal(["Column1", "Column2", "a"]);
    }

    [Fact]
    public void ScanColumnNames_WithTwoWhitespaceOnlyHeaderCells_AutoNamesEachColumn()
    {
        // Arrange
        File.WriteAllText(_testFilePath, " , ,a\n1,2,3");

        // Act
        IReadOnlyList<string> names = ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        names.Should().Equal(["Column1", "Column2", "a"]);
    }

    [Fact]
    public void ScanColumnNames_WithThreeBlankHeaderCells_AutoNamesEachColumn()
    {
        // Arrange
        File.WriteAllText(_testFilePath, ",,\n1,2,3");

        // Act
        IReadOnlyList<string> names = ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        names.Should().Equal(["Column1", "Column2", "Column3"]);
    }

    [Fact]
    public void ScanColumnNames_WithEmptyFile_ReturnsEmptyList()
    {
        // Arrange
        File.WriteAllText(_testFilePath, string.Empty);

        // Act
        IReadOnlyList<string> names = ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        names.Should().BeEmpty();
    }

    [Fact]
    public void ScanColumnNames_WithLeadingBlankLine_ReturnsSingleAutoNamedColumn()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "\n");

        // Act
        IReadOnlyList<string> names = ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        names.Should().Equal(["Column1"]);
    }

    [Fact]
    public void ScanColumnNames_WithLeadingBlankLineFollowedByMultiColumnRow_ReturnsFirstRowNamesOnly()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "\na,b\n1,2\n");

        // Act
        IReadOnlyList<string> names = ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        names.Should().Equal(["Column1"]);
    }

    [Fact]
    public void ScanColumnNames_WithMixedExplicitDuplicateAndBlank_ThrowsInvalidOperationException()
    {
        // Arrange
        File.WriteAllText(_testFilePath, "a,,a\n1,2,3");

        // Act
        Action act = () => ColumnNameScanner.ScanColumnNames(_testFilePath);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*'a'*");
    }
}

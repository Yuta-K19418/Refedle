using AwesomeAssertions;
using nietras.SeparatedValues;
using Refedle.Engine.IO.Csv;

namespace Refedle.Tests.Engine.IO.Csv;

public sealed class CsvColumnNamesTests
{
    // SepReader takes ownership of the StreamReader and disposes it, so each test's using
    // declaration disposes the stream; CA2000 cannot see the ownership transfer.
#pragma warning disable CA2000
    private static SepReader CreateReader(string text) =>
        CsvSep.From(new StreamReader(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text))));
#pragma warning restore CA2000

    [Fact]
    public void ReadFrom_WithEmptyInput_ReturnsEmptyArray()
    {
        // Arrange
        using SepReader reader = CreateReader("");

        // Act
        string[] names = CsvColumnNames.ReadFrom(reader);

        // Assert
        names.Should().BeEmpty();
    }

    [Fact]
    public void ReadFrom_ReadsOnlyFirstRow_LeavesReaderAtFirstRow()
    {
        // Arrange
        using SepReader reader = CreateReader("a,b\n1,2\n");

        // Act
        string[] names = CsvColumnNames.ReadFrom(reader);

        // Assert
        names.Should().Equal(["a", "b"]);
        reader.MoveNext().Should().BeTrue();
        reader.Current[0].ToString().Should().Be("1");
        reader.Current[1].ToString().Should().Be("2");
    }

    [Fact]
    public void ReadFrom_WithHeaderOnlyInput_ReturnsNamesAndNoFurtherRows()
    {
        // Arrange
        using SepReader reader = CreateReader("a,b\n");

        // Act
        string[] names = CsvColumnNames.ReadFrom(reader);

        // Assert
        names.Should().Equal(["a", "b"]);
        reader.MoveNext().Should().BeFalse();
    }

    [Fact]
    public void ReadFrom_WithBlankCells_AutoNamesByOneBasedPosition()
    {
        // Arrange
        using SepReader reader = CreateReader(",b,\n");

        // Act
        string[] names = CsvColumnNames.ReadFrom(reader);

        // Assert
        names.Should().Equal(["Column1", "b", "Column3"]);
    }

    [Fact]
    public void ReadFrom_WithWhitespaceOnlyCells_AutoNamesByOneBasedPosition()
    {
        // Arrange
        using SepReader reader = CreateReader("  ,\t,c\n");

        // Act
        string[] names = CsvColumnNames.ReadFrom(reader);

        // Assert
        names.Should().Equal(["Column1", "Column2", "c"]);
    }

    [Fact]
    public void ReadFrom_WithQuotedEmptyCell_AutoNamesColumn()
    {
        // Arrange
        using SepReader reader = CreateReader("\"\",b\n");

        // Act
        string[] names = CsvColumnNames.ReadFrom(reader);

        // Assert
        names.Should().Equal(["Column1", "b"]);
    }

    [Fact]
    public void ReadFrom_WithExplicitDuplicate_ThrowsInvalidOperationExceptionNamingDuplicate()
    {
        // Arrange
        using SepReader reader = CreateReader("x,y,x\n");

        // Act
        Action act = () => CsvColumnNames.ReadFrom(reader);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("Duplicate column name found: 'x'");
    }

    [Fact]
    public void ReadFrom_WithAutoNameCollidingWithExplicitName_Throws()
    {
        // Arrange
        using SepReader reader = CreateReader("Column2,,age\n");

        // Act
        Action act = () => CsvColumnNames.ReadFrom(reader);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("Duplicate column name found: 'Column2'");
    }

    [Fact]
    public void ReadFrom_WithCaseDifferingNames_DoesNotTreatThemAsDuplicates()
    {
        // Arrange
        using SepReader reader = CreateReader("a,A\n");

        // Act
        string[] names = CsvColumnNames.ReadFrom(reader);

        // Assert
        names.Should().Equal(["a", "A"]);
    }

    [Fact]
    public void ReadFrom_WithNullReader_ThrowsArgumentNullException()
    {
        // Arrange
        SepReader? reader = null;

        // Act
        Action act = () => CsvColumnNames.ReadFrom(reader!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }
}

using AwesomeAssertions;
using Refedle.Engine.Models;
using Refedle.Engine.Types;

namespace Refedle.Tests.Engine.Models;

public sealed class SchemaTests
{
    [Fact]
    public void GetColumn_WithExistingName_ReturnsColumn()
    {
        // Arrange
        TableSchema schema = CreateTableSchema();

        // Act
        ColumnSchema? column = schema.GetColumn("name");

        // Assert
        column.Should().NotBeNull();
        column.Name.Should().Be("name");
        column.Type.Should().Be(ColumnType.Text);
    }

    [Fact]
    public void GetColumn_WithMissingName_ReturnsNull()
    {
        // Arrange
        TableSchema schema = CreateTableSchema();

        // Act
        ColumnSchema? column = schema.GetColumn("missing");

        // Assert
        column.Should().BeNull();
    }

    [Fact]
    public void ContainsColumn_WithExistingAndMissingNames_ReturnsExpectedValues()
    {
        // Arrange
        TableSchema schema = CreateTableSchema();

        // Act
        bool containsId = schema.ContainsColumn("id");
        bool containsMissing = schema.ContainsColumn("missing");

        // Assert
        containsId.Should().BeTrue();
        containsMissing.Should().BeFalse();
    }

    [Fact]
    public void ColumnCount_WithThreeColumns_ReturnsThree()
    {
        // Arrange
        TableSchema schema = CreateTableSchema();

        // Act
        int count = schema.ColumnCount;

        // Assert
        count.Should().Be(3);
    }

    [Fact]
    public void Constructor_WithDuplicateColumnNames_ThrowsArgumentException()
    {
        // Arrange

        // Act
        Func<TableSchema> act = () => new TableSchema
        {
            Columns =
            [
                new() { Name = "id", Type = ColumnType.WholeNumber, ColumnIndex = 0 },
                new() { Name = "id", Type = ColumnType.Text, ColumnIndex = 1 },
            ],
            SourceFormat = DataFormat.JsonArray,
        };

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("value");
    }

    [Fact]
    public void Constructor_WithMultipleDuplicateColumnNames_ThrowsArgumentException()
    {
        // Arrange

        // Act
        Func<TableSchema> act = () => new TableSchema
        {
            Columns =
            [
                new() { Name = "id", Type = ColumnType.WholeNumber, ColumnIndex = 0 },
                new() { Name = "name", Type = ColumnType.Text, ColumnIndex = 1 },
                new() { Name = "id", Type = ColumnType.Text, ColumnIndex = 2 },
                new() { Name = "name", Type = ColumnType.Text, ColumnIndex = 3 },
            ],
            SourceFormat = DataFormat.JsonArray,
        };

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("value");
    }

    [Fact]
    public void ColumnSchema_WithNullName_ThrowsArgumentNullException()
    {
        // Arrange

        // Act
        Func<ColumnSchema> act = () => new ColumnSchema { Name = null!, Type = ColumnType.Text, ColumnIndex = 0 };

        // Assert
        act.Should().Throw<ArgumentNullException>().WithParameterName("value");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void ColumnSchema_WithEmptyOrWhitespaceName_KeepsTheNameAsIs(string name)
    {
        // Arrange
        ColumnType type = ColumnType.Text;

        // Act
        ColumnSchema column = new() { Name = name, Type = type, ColumnIndex = 0 };

        // Assert
        column.Name.Should().Be(name);
    }

    [Fact]
    public void ColumnSchema_WithNegativeColumnIndex_ThrowsArgumentOutOfRangeException()
    {
        // Arrange

        // Act
        Func<ColumnSchema> act = () => new ColumnSchema { Name = "test", Type = ColumnType.Text, ColumnIndex = -1 };

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TableSchema_WithNoColumns_ThrowsArgumentException()
    {
        // Arrange

        // Act
        Func<TableSchema> act = () => new TableSchema { Columns = [], SourceFormat = DataFormat.JsonArray };

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("value");
    }

    [Fact]
    public void Constructor_WithValidColumns_DoesNotThrow()
    {
        // Arrange

        // Act
        Func<TableSchema> act = () => new TableSchema
        {
            Columns = [new() { Name = "id", Type = ColumnType.WholeNumber, ColumnIndex = 0 }],
            SourceFormat = DataFormat.JsonArray,
        };

        // Assert
        act.Should().NotThrow();
    }

    private static TableSchema CreateTableSchema()
    {
        return new TableSchema
        {
            Columns =
            [
                new() { Name = "id", Type = ColumnType.WholeNumber, ColumnIndex = 0 },
                new() { Name = "name", Type = ColumnType.Text, ColumnIndex = 1 },
                new() { Name = "price", Type = ColumnType.FloatingPoint, ColumnIndex = 2 },
            ],
            SourceFormat = DataFormat.JsonArray,
        };
    }
}

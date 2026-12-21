using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Models;
using Refedle.Engine.Types;

namespace Refedle.Tests.App.Tui.UI.Views;

public sealed class FocusedTableSourceTests
{
    private static readonly IReadOnlyList<FocusedTableRow> _defaultRows =
    [
        new FocusedTableRow("{\"name\": \"Alice\", \"age\": 30}"u8.ToArray(), "[0]"),
        new FocusedTableRow("{\"name\": \"Bob\", \"age\": 25}"u8.ToArray(), "[1]"),
    ];

    private static readonly TableSchema _defaultSchema = new()
    {
        Columns =
        [
            new ColumnSchema { Name = "name", Type = ColumnType.Text, IsNullable = false, ColumnIndex = 0 },
            new ColumnSchema { Name = "age", Type = ColumnType.WholeNumber, IsNullable = false, ColumnIndex = 1 },
        ],
        SourceFormat = DataFormat.JsonLines,
    };

    private static DrillDownState CreateState(
        IReadOnlyList<FocusedTableRow>? rows = null,
        TableSchema? schema = null) =>
        new(rows ?? _defaultRows, schema ?? _defaultSchema, ViewMode.JsonLinesTree, KeyPath: [], ActionStack: []);

    [Fact]
    public void Constructor_NullDrillDownState_ThrowsArgumentNullException()
    {
        // Arrange

        // Act
        Func<FocusedTableSource> act = () => new FocusedTableSource(drillDown: null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Rows_ReturnsRowCount()
    {
        // Arrange
        FocusedTableSource source = new(CreateState());

        // Act
        long rows = source.TotalRows;

        // Assert
        rows.Should().Be(2);
    }

    [Fact]
    public void Columns_ReturnsSchemaColumnCountPlusOne()
    {
        // Arrange
        FocusedTableSource source = new(CreateState());

        // Act
        int columns = source.Columns;

        // Assert
        columns.Should().Be(3);
    }

    [Fact]
    public void ColumnNames_ReturnsHashFollowedByTypeLabeledSchemaColumnNames()
    {
        // Arrange
        FocusedTableSource source = new(CreateState());

        // Act
        string[] columnNames = source.ColumnNames;

        // Assert
        columnNames.Should().Equal("#", "name (text)", "age (number)");
    }

    [Fact]
    public void RawColumnNames_ReturnsHashFollowedByRawSchemaColumnNames()
    {
        // Arrange
        FocusedTableSource source = new(CreateState());

        // Act
        string[] rawColumnNames = source.RawColumnNames;

        // Assert
        rawColumnNames.Should().Equal("#", "name", "age");
    }

    [Theory]
    [InlineData(0, "[0]")]
    [InlineData(1, "[1]")]
    public void Indexer_HashColumn_ReturnsRowHashValue(int row, string expected)
    {
        // Arrange
        FocusedTableSource source = new(CreateState());

        // Act
        object hashCell = source[row, 0];

        // Assert
        hashCell.Should().Be(expected);
    }

    [Fact]
    public void Indexer_NonHashColumn_DelegatesToJsonObjectCellExtractor()
    {
        // Arrange
        FocusedTableSource source = new(CreateState());

        // Act
        object cell = source[0, 1];

        // Assert
        cell.Should().Be("Alice");
    }

    [Fact]
    public void Indexer_NonHashColumn_SecondColumn_ReturnsCorrectValue()
    {
        // Arrange
        FocusedTableSource source = new(CreateState());

        // Act
        object cell = source[0, 2];

        // Assert
        cell.Should().Be("30");
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(2, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 3)]
    public void Indexer_OutOfBounds_ThrowsArgumentOutOfRangeException(int row, int col)
    {
        // Arrange
        FocusedTableSource source = new(CreateState());

        // Act
        Func<object> act = () => source[row, col];

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}

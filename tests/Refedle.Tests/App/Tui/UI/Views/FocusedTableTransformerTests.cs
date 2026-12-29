using AwesomeAssertions;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Types;
using static Refedle.Tests.App.Tui.UI.TestSchemas;

namespace Refedle.Tests.App.Tui.UI.Views;

public sealed class FocusedTableTransformerTests
{
    // -------------------------------------------------------------------------
    // Create — null guards
    // -------------------------------------------------------------------------

    [Fact]
    public void Create_WithNullSource_ThrowsArgumentNullException()
    {
        // Arrange
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text));

        // Act
        Func<FocusedTableTransformer> act = () => FocusedTableTransformer.Create(source: null!, [], schema, []);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Create_WithNullOriginalSchema_ThrowsArgumentNullException()
    {
        // Arrange
        StringRowsFakeTableSource source = new([["[0]", "A"]], ["#", "name"]);

        // Act
        Func<FocusedTableTransformer> act = () => FocusedTableTransformer.Create(source, source.Rows, originalSchema: null!, []);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Create_WithNullActions_ThrowsArgumentNullException()
    {
        // Arrange
        StringRowsFakeTableSource source = new([["[0]", "A"]], ["#", "name"]);
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text));

        // Act
        Func<FocusedTableTransformer> act = () => FocusedTableTransformer.Create(source, source.Rows, schema, actions: null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    // -------------------------------------------------------------------------
    // Schema transformation — "#" pseudo column
    // -------------------------------------------------------------------------

    [Fact]
    public void Create_WithEmptyActions_PrependsHashColumnToLabeledSchema()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A", "1"],
                ["[1]", "B", "2"],
            ],
            ["#", "name", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text), ("val", ColumnType.WholeNumber));

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, []);

        // Assert
        transformer.ColumnNames.Should().Equal("#", "name (text)", "val (number)");
        transformer.RawColumnNames.Should().Equal("#", "name", "val");
        transformer.Columns.Should().Be(3);
        transformer[0, 0].Should().Be("[0]");
    }

    [Fact]
    public void HashColumn_WhenActionsTargetLiteralHashName_IsSilentlySkipped()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A", "1"],
            ],
            ["#", "name", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text), ("val", ColumnType.WholeNumber));
        IReadOnlyList<IMorphAction> actions =
        [
            new RenameColumnAction { OldName = "#", NewName = "hash" },
            new DeleteColumnAction { ColumnName = "#" },
            new FillColumnAction { ColumnName = "#", Value = "X" },
        ];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);

        // Assert
        transformer.ColumnNames.Should().Equal("#", "name (text)", "val (number)");
        transformer.Columns.Should().Be(3);
        transformer[0, 0].Should().Be("[0]");
    }

    // -------------------------------------------------------------------------
    // Filter — absent column
    // -------------------------------------------------------------------------

    public static TheoryData<IMorphAction[]> ActionsFilteringAbsentColumn => new()
    {
        new IMorphAction[] { FilterAction.Create("ghost", FilterOperator.NotEquals, ComparisonType.Text, "A").Value },
        new IMorphAction[]
        {
            new RenameColumnAction { OldName = "name", NewName = "label" },
            FilterAction.Create("name", FilterOperator.Equals, ComparisonType.Text, "A").Value,
        },
        new IMorphAction[]
        {
            new DeleteColumnAction { ColumnName = "name" },
            FilterAction.Create("name", FilterOperator.Equals, ComparisonType.Text, "A").Value,
        },
    };

    [Theory]
    [MemberData(nameof(ActionsFilteringAbsentColumn))]
    public void Create_WithFilterOnAbsentColumn_ExposesNoRows(IMorphAction[] actions)
    {
        // Arrange
        StringRowsFakeTableSource source = new([["[0]", "A"]], ["#", "name"]);
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text));

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);

        // Assert
        transformer.TotalRows.Should().Be(0);
    }

    [Fact]
    public void Create_WithFilterOnHashColumn_KeepsAllRows()
    {
        // Arrange
        StringRowsFakeTableSource source = new([["[0]", "A"]], ["#", "name"]);
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
            [FilterAction.Create("#", FilterOperator.Equals, ComparisonType.Text, "[9]").Value];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);

        // Assert
        transformer.TotalRows.Should().Be(1);
    }

    // -------------------------------------------------------------------------
    // Schema transformation — Rename
    // -------------------------------------------------------------------------

    [Fact]
    public void Create_WithRenameAction_RenamesColumnAndKeepsValuesUnchanged()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A", "1"],
                ["[1]", "B", "2"],
            ],
            ["#", "name", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text), ("val", ColumnType.WholeNumber));
        IReadOnlyList<IMorphAction> actions = [new RenameColumnAction { OldName = "name", NewName = "label" }];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);

        // Assert
        transformer.ColumnNames.Should().Equal("#", "label (text)", "val (number)");
        transformer.RawColumnNames.Should().Equal("#", "label", "val");
        transformer[0, 1].Should().Be("A");
        transformer[1, 1].Should().Be("B");
    }

    // -------------------------------------------------------------------------
    // Schema transformation — Delete
    // -------------------------------------------------------------------------

    [Fact]
    public void Create_WithDeleteAction_RemovesColumnAndResolvesRemainingColumnsAtOffset()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A", "1"],
                ["[1]", "B", "2"],
            ],
            ["#", "name", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text), ("val", ColumnType.WholeNumber));
        IReadOnlyList<IMorphAction> actions = [new DeleteColumnAction { ColumnName = "name" }];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);

        // Assert
        transformer.ColumnNames.Should().Equal("#", "val (number)");
        transformer.Columns.Should().Be(2);
        transformer[1, 0].Should().Be("[1]");
        transformer[1, 1].Should().Be("2");
    }

    // -------------------------------------------------------------------------
    // Schema transformation — Cast
    // -------------------------------------------------------------------------

    [Fact]
    public void Create_WithCastAction_UpdatesTypeLabelAndFormatsCellValues()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A", "1.50"],
            ],
            ["#", "name", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text), ("val", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
            [new CastColumnAction { ColumnName = "val", TargetType = ColumnType.FloatingPoint }];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);

        // Assert
        transformer.ColumnNames.Should().Equal("#", "name (text)", "val (float)");
        transformer[0, 2].Should().Be("1.5");
    }

    // -------------------------------------------------------------------------
    // Row resolution — Filter
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Create_WithFilterAction_RowsNarrowToMatchingSourceRows()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A", "1"],
                ["[1]", "B", "2"],
                ["[2]", "C", "3"],
            ],
            ["#", "name", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text), ("val", ColumnType.WholeNumber));
        IReadOnlyList<IMorphAction> actions =
            [FilterAction.Create("name", FilterOperator.Equals, ComparisonType.Text, "B").Value];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);
        FocusedTableFilterRowIndexer indexer = transformer.FilterRowIndexer.Should().BeOfType<FocusedTableFilterRowIndexer>().Subject;
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        transformer.TotalRows.Should().Be(1);
        transformer[0, 0].Should().Be("[1]");
        transformer[0, 1].Should().Be("B");
        transformer[0, 2].Should().Be("2");
    }

    [Fact]
    public async Task Filter_MultipleFilterActions_CombinesWithAndSemantics()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A", "1"],
                ["[1]", "B", "2"],
                ["[2]", "B", "3"],
            ],
            ["#", "name", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text), ("val", ColumnType.WholeNumber));
        IReadOnlyList<IMorphAction> actions =
        [
            FilterAction.Create("name", FilterOperator.Equals, ComparisonType.Text, "B").Value,
            FilterAction.Create("val", FilterOperator.GreaterThan, ComparisonType.Number, "2").Value,
        ];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);
        FocusedTableFilterRowIndexer indexer = transformer.FilterRowIndexer.Should().BeOfType<FocusedTableFilterRowIndexer>().Subject;
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        transformer.TotalRows.Should().Be(1);
        transformer[0, 0].Should().Be("[2]");
        transformer[0, 1].Should().Be("B");
        transformer[0, 2].Should().Be("3");
    }

    [Fact]
    public async Task Filter_AfterRename_UsesCurrentActionStackColumnNames()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A", "1"],
                ["[1]", "B", "2"],
            ],
            ["#", "name", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text), ("val", ColumnType.WholeNumber));
        IReadOnlyList<IMorphAction> actions =
        [
            new RenameColumnAction { OldName = "name", NewName = "label" },
            FilterAction.Create("label", FilterOperator.Equals, ComparisonType.Text, "B").Value,
        ];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);
        FocusedTableFilterRowIndexer indexer = transformer.FilterRowIndexer.Should().BeOfType<FocusedTableFilterRowIndexer>().Subject;
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert
        transformer.TotalRows.Should().Be(1);
        transformer[0, 1].Should().Be("B");
    }

    [Fact]
    public async Task Filter_NumberComparisonOnTextColumn_MatchesNumericRows()
    {
        // Arrange — the comparison follows the filter's comparison type, not the Text column type
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "10"],
                ["[1]", "50"],
                ["[2]", "abc"],
                ["[3]", "30"],
            ],
            ["#", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("val", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
            [FilterAction.Create("val", FilterOperator.GreaterThan, ComparisonType.Number, "20").Value];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);
        FocusedTableFilterRowIndexer indexer = transformer.FilterRowIndexer.Should().BeOfType<FocusedTableFilterRowIndexer>().Subject;
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert — numeric rows compare as numbers even on a Text column
        transformer.TotalRows.Should().Be(2);
        transformer[0, 1].Should().Be("50");
        transformer[1, 1].Should().Be("30");
    }

    [Fact]
    public async Task Filter_TimestampComparisonOnTextColumn_MatchesLaterRows()
    {
        // Arrange — the comparison follows the filter's comparison type, not the Text column type
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "2024-06-14"],
                ["[1]", "2024-06-16"],
                ["[2]", "abc"],
            ],
            ["#", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("val", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
            [FilterAction.Create("val", FilterOperator.GreaterThan, ComparisonType.Timestamp, "2024-06-15").Value];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);
        FocusedTableFilterRowIndexer indexer = transformer.FilterRowIndexer.Should().BeOfType<FocusedTableFilterRowIndexer>().Subject;
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert — only the row with the strictly later timestamp matches
        transformer.TotalRows.Should().Be(1);
        transformer[0, 1].Should().Be("2024-06-16");
    }

    [Fact]
    public void FilterRowIndexer_WithoutFilterAction_IsNull()
    {
        // Arrange
        StringRowsFakeTableSource source = new([["[0]", "A"]], ["#", "name"]);
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text));

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, []);

        // Assert
        transformer.FilterRowIndexer.Should().BeNull();
    }

    [Fact]
    public void Create_WithFilterAction_DoesNotScanRowsUntilIndexIsBuilt()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A"],
                ["[1]", "B"],
            ],
            ["#", "name"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
            [FilterAction.Create("name", FilterOperator.Equals, ComparisonType.Text, "B").Value];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);

        // Assert
        transformer.FilterRowIndexer.Should().NotBeNull();
        transformer.TotalRows.Should().Be(0);
    }

    // -------------------------------------------------------------------------
    // Cell resolution — Fill
    // -------------------------------------------------------------------------

    [Fact]
    public void Create_WithFillAction_AllCellsOfColumnReturnFillValue()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A", "1"],
                ["[1]", "B", "2"],
            ],
            ["#", "name", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text), ("val", ColumnType.WholeNumber));
        IReadOnlyList<IMorphAction> actions = [new FillColumnAction { ColumnName = "val", Value = "N/A" }];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);

        // Assert
        transformer.ColumnNames.Should().Equal("#", "name (text)", "val (text)");
        transformer[0, 2].Should().Be("N/A");
        transformer[1, 2].Should().Be("N/A");
    }

    // -------------------------------------------------------------------------
    // Cell resolution — FormatTimestamp
    // -------------------------------------------------------------------------

    [Fact]
    public void Create_WithFormatTimestampAction_ReformatsTimestampCells()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "2024-01-02T03:04:05"],
            ],
            ["#", "created_at"]
        );
        TableSchema schema = MakeJsonArraySchema(("created_at", ColumnType.Timestamp));
        IReadOnlyList<IMorphAction> actions =
        [
            new FormatTimestampAction
            {
                ColumnName = "created_at",
                TargetFormat = "yyyy/MM/dd",
            },
        ];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);

        // Assert
        transformer.ColumnNames.Should().Equal("#", "created_at (datetime)");
        transformer[0, 0].Should().Be("[0]");
        transformer[0, 1].Should().Be("2024/01/02");
    }

    [Fact]
    public void Create_WithFormatTimestampAction_LeavesOtherTimestampColumnsRaw()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "2024-01-15T09:30:00", "2024-03-20T14:05:33"],
            ],
            ["#", "created_at", "updated_at"]
        );
        TableSchema schema = MakeJsonArraySchema(
            ("created_at", ColumnType.Timestamp),
            ("updated_at", ColumnType.Timestamp)
        );
        IReadOnlyList<IMorphAction> actions =
        [
            new FormatTimestampAction
            {
                ColumnName = "created_at",
                TargetFormat = "yyyy/MM/dd",
            },
        ];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);
        object hash = transformer[0, 0];
        object targeted = transformer[0, 1];
        object untouched = transformer[0, 2];

        // Assert
        hash.Should().Be("[0]");
        targeted.Should().Be("2024/01/15");
        untouched.Should().Be("2024-03-20T14:05:33");
    }

    [Fact]
    public void Create_WithCastAndDelete_FormatsOnlyTargetAfterHashColumn()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [["[0]", "discard", "007", "1.50"]],
            ["#", "drop", "count", "price"]
        );
        TableSchema schema = MakeJsonArraySchema(
            ("drop", ColumnType.Text),
            ("count", ColumnType.Text),
            ("price", ColumnType.FloatingPoint)
        );
        IReadOnlyList<IMorphAction> actions =
        [
            new CastColumnAction { ColumnName = "count", TargetType = ColumnType.WholeNumber },
            new DeleteColumnAction { ColumnName = "drop" },
        ];

        // Act
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, actions);

        // Assert
        transformer[0, 0].Should().Be("[0]");
        transformer[0, 1].Should().Be("7");
        transformer[0, 2].Should().Be("1.50");
    }

    // -------------------------------------------------------------------------
    // Cell resolution — bounds and disposal guards
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 3)]
    public void Indexer_OutOfBounds_ThrowsArgumentOutOfRangeException(int row, int col)
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A", "1"],
            ],
            ["#", "name", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text), ("val", ColumnType.WholeNumber));
        using FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, []);

        // Act
        Func<object> act = () => _ = transformer[row, col];

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Indexer_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["[0]", "A", "1"],
            ],
            ["#", "name", "val"]
        );
        TableSchema schema = MakeJsonArraySchema(("name", ColumnType.Text), ("val", ColumnType.WholeNumber));
        FocusedTableTransformer transformer = FocusedTableTransformer.Create(source, source.Rows, schema, []);
        transformer.Dispose();

        // Act
        Func<object> act = () => _ = transformer[0, 0];

        // Assert
        act.Should().Throw<ObjectDisposedException>();
    }
}

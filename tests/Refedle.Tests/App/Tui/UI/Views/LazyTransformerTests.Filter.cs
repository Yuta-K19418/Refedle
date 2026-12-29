using AwesomeAssertions;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine.IO.Csv;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Types;
using Refedle.TestHelpers.IO;
using static Refedle.Tests.App.Tui.UI.TestSchemas;

namespace Refedle.Tests.App.Tui.UI.Views;

public sealed partial class LazyTransformerTests
{
    // -------------------------------------------------------------------------
    // Filter — Equals
    // -------------------------------------------------------------------------

    [Fact]
    public void Filter_EqualsOperator_OnlyMatchingRowsReturned()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["Alice"],
                ["Bob"],
                ["Alice"],
            ],
            ["Name"]
        );
        TableSchema schema = MakeCsvSchema(("Name", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
        [
            FilterAction.Create("Name", FilterOperator.Equals, ComparisonType.Text, "Alice").Value,
        ];

        // Act — rows 0 and 2 match "Alice"
        using LazyTransformer transformer = MakeFilteredTransformer(source, schema, actions, [0, 2]);

        // Assert
        transformer.TotalRows.Should().Be(2);
        transformer[0, 0].Should().Be("Alice");
        transformer[1, 0].Should().Be("Alice");
    }

    [Fact]
    public void Filter_ContainsOperator_SubstringMatchingRowsReturned()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["apple"],
                ["banana"],
                ["apricot"],
                ["cherry"],
            ],
            ["Fruit"]
        );
        TableSchema schema = MakeCsvSchema(("Fruit", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
        [
            FilterAction.Create("Fruit", FilterOperator.Contains, ComparisonType.Text, "ap").Value,
        ];

        // Act — rows 0 ("apple") and 2 ("apricot") contain "ap"
        using LazyTransformer transformer = MakeFilteredTransformer(source, schema, actions, [0, 2]);

        // Assert
        transformer.TotalRows.Should().Be(2);
        transformer[0, 0].Should().Be("apple");
        transformer[1, 0].Should().Be("apricot");
    }

    // -------------------------------------------------------------------------
    // Filter — AND semantics
    // -------------------------------------------------------------------------

    [Fact]
    public void Filter_MultipleFilterActions_AppliesAndSemantics()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["Alice", "30"],
                ["Bob", "25"],
                ["Alice", "20"],
                ["Charlie", "30"],
            ],
            ["Name", "Age"]
        );
        TableSchema schema = MakeCsvSchema(("Name", ColumnType.Text), ("Age", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
        [
            FilterAction.Create("Name", FilterOperator.Equals, ComparisonType.Text, "Alice").Value,
            FilterAction.Create("Age", FilterOperator.Equals, ComparisonType.Text, "30").Value,
        ];

        // Act — only row 0 ("Alice", "30") matches both filters
        using LazyTransformer transformer = MakeFilteredTransformer(source, schema, actions, [0]);

        // Assert
        transformer.TotalRows.Should().Be(1);
        transformer[0, 0].Should().Be("Alice");
        transformer[0, 1].Should().Be("30");
    }

    [Fact]
    public void Filter_NoMatchingRows_RowsIsZero()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["Alice"],
                ["Bob"],
            ],
            ["Name"]
        );
        TableSchema schema = MakeCsvSchema(("Name", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
        [
            FilterAction.Create("Name", FilterOperator.Equals, ComparisonType.Text, "Charlie").Value,
        ];

        // Act — no rows match "Charlie"
        using LazyTransformer transformer = MakeFilteredTransformer(source, schema, actions, []);

        // Assert
        transformer.TotalRows.Should().Be(0);
    }

    // -------------------------------------------------------------------------
    // Filter — column resolution
    // -------------------------------------------------------------------------

    [Fact]
    public void Filter_TargetingRenamedColumn_CorrectlyResolved()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["Alice"],
                ["Bob"],
            ],
            ["Name"]
        );
        TableSchema schema = MakeCsvSchema(("Name", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
        [
            new RenameColumnAction { OldName = "Name", NewName = "FullName" },
            FilterAction.Create("FullName", FilterOperator.Equals, ComparisonType.Text, "Alice").Value,
        ];

        // Act — only row 0 ("Alice") matches
        using LazyTransformer transformer = MakeFilteredTransformer(source, schema, actions, [0]);

        // Assert
        transformer.TotalRows.Should().Be(1);
        transformer[0, 0].Should().Be("Alice");
    }

    public static TheoryData<IMorphAction[]> ActionsFilteringAbsentColumn => new()
    {
        new IMorphAction[] { CreateTextFilter("ghost", FilterOperator.Equals, "Alice") },
        new IMorphAction[] { CreateTextFilter("ghost", FilterOperator.NotEquals, "Alice") },
        new IMorphAction[]
        {
            new RenameColumnAction { OldName = "Name", NewName = "FullName" },
            CreateTextFilter("Name", FilterOperator.Equals, "Alice"),
        },
        new IMorphAction[]
        {
            new DeleteColumnAction { ColumnName = "Status" },
            CreateTextFilter("Status", FilterOperator.Equals, "active"),
        },
        new IMorphAction[]
        {
            CreateTextFilter("Name", FilterOperator.Equals, "Alice"),
            CreateTextFilter("ghost", FilterOperator.Equals, "Alice"),
        },
    };

    [Theory]
    [MemberData(nameof(ActionsFilteringAbsentColumn))]
    public void Create_WithFilterOnAbsentColumn_ExposesNoRows(IMorphAction[] actions)
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["Alice", "active"],
                ["Bob", "inactive"],
            ],
            ["Name", "Status"]
        );
        TableSchema schema = MakeCsvSchema(("Name", ColumnType.Text), ("Status", ColumnType.Text));

        // Act
        using LazyTransformer transformer = MakeFilteredTransformer(source, schema, actions, [0]);

        // Assert
        transformer.TotalRows.Should().Be(0);
    }

    public static TheoryData<IMorphAction[]> ActionsFilteringRemovedJsonLinesName => new()
    {
        new IMorphAction[]
        {
            new RenameColumnAction { OldName = "late", NewName = "x" },
            CreateTextFilter("late", FilterOperator.Equals, "v"),
        },
        new IMorphAction[]
        {
            new DeleteColumnAction { ColumnName = "Name" },
            CreateTextFilter("Name", FilterOperator.NotEquals, "v"),
        },
    };

    [Theory]
    [MemberData(nameof(ActionsFilteringRemovedJsonLinesName))]
    public void CreateForJsonLines_WithFilterOnRemovedName_ExposesNoRows(IMorphAction[] actions)
    {
        // Arrange
        StringRowsFakeTableSource source = new([["Alice"]], ["Name"]);
        TableSchema schema = MakeCsvSchema(("Name", ColumnType.Text));

        // Act
        using LazyTransformer transformer = LazyTransformer.CreateForJsonLines(
            source, schema, actions, (_, _) => new SyncFilterRowIndexer([0]));

        // Assert
        transformer.TotalRows.Should().Be(0);
    }

    private static FilterAction CreateTextFilter(string column, FilterOperator filterOperator, string value) =>
        FilterAction.Create(column, filterOperator, ComparisonType.Text, value).Value;

    [Fact]
    public void CreateForJsonLines_WithFilterOnUnknownColumn_PassesSchemaAndUnknownNamesToFactory()
    {
        // Arrange
        StringRowsFakeTableSource source = new([["Alice"]], ["Name"]);
        TableSchema schema = MakeCsvSchema(("Name", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
            [FilterAction.Create("late", FilterOperator.Equals, ComparisonType.Text, "v").Value];
        List<string> columnNames = [];

        // Act
        using LazyTransformer transformer = LazyTransformer.CreateForJsonLines(source, schema, actions, (_, names) =>
        {
            columnNames.AddRange(names);
            return new SyncFilterRowIndexer([]);
        });

        // Assert
        columnNames.Should().Equal("Name", "late");
        transformer.ColumnNames.Should().ContainSingle();
        transformer.TotalRows.Should().Be(0);
    }

    // -------------------------------------------------------------------------
    // Filter — numeric operators
    // -------------------------------------------------------------------------

    [Fact]
    public void Filter_GreaterThanOnWholeNumberColumn_ReturnsMatchingRows()
    {
        // Arrange
        StringRowsFakeTableSource source = new(
            [
                ["10"],
                ["50"],
                ["30"],
                ["5"],
            ],
            ["Score"]
        );
        TableSchema schema = MakeCsvSchema(("Score", ColumnType.WholeNumber));
        IReadOnlyList<IMorphAction> actions =
        [
            FilterAction.Create("Score", FilterOperator.GreaterThan, ComparisonType.Number, "20").Value,
        ];

        // Act — rows 1 (50) and 2 (30) are greater than 20
        using LazyTransformer transformer = MakeFilteredTransformer(source, schema, actions, [1, 2]);

        // Assert
        transformer.TotalRows.Should().Be(2);
        transformer[0, 0].Should().Be("50");
        transformer[1, 0].Should().Be("30");
    }

    [Fact]
    public async Task Filter_NumberComparisonOnTextColumn_MatchesNumericRows()
    {
        // Arrange — the comparison follows the filter's comparison type, not the Text column type
        using TempFile csvFile = TempFile.ReservePath(".csv");
        await File.WriteAllLinesAsync(csvFile.Path, ["Word", "10", "abc", "50", "40.5"]);
        DataRowIndexer rowIndexer = new(csvFile.Path);
        rowIndexer.BuildIndex();
        StringRowsFakeTableSource source = new(
            [
                ["10"],
                ["abc"],
                ["50"],
                ["40.5"],
            ],
            ["Word"]
        );
        TableSchema schema = MakeCsvSchema(("Word", ColumnType.Text));
        IReadOnlyList<IMorphAction> actions =
        [
            FilterAction.Create("Word", FilterOperator.GreaterThan, ComparisonType.Number, "20").Value,
        ];

        // Act
        using LazyTransformer transformer = LazyTransformer.Create(
            source,
            schema,
            actions,
            specs => new FilterRowIndexer(rowIndexer, sourceColumnCount: 1, specs));
        FilterRowIndexer indexer = transformer.FilterRowIndexer.Should().BeOfType<FilterRowIndexer>().Subject;
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert — numeric rows compare as numbers even on a Text column
        transformer.TotalRows.Should().Be(2);
        transformer[0, 0].Should().Be("50");
        transformer[1, 0].Should().Be("40.5");
    }

    [Fact]
    public async Task Filter_NumberComparisonOnWholeNumberColumn_MatchesDecimalValue()
    {
        // Arrange — a decimal raw value is not whole-parseable, but the column type is irrelevant
        using TempFile csvFile = TempFile.ReservePath(".csv");
        await File.WriteAllLinesAsync(csvFile.Path, ["Score", "40", "40.5", "41", "39"]);
        DataRowIndexer rowIndexer = new(csvFile.Path);
        rowIndexer.BuildIndex();
        StringRowsFakeTableSource source = new(
            [
                ["40"],
                ["40.5"],
                ["41"],
                ["39"],
            ],
            ["Score"]
        );
        TableSchema schema = MakeCsvSchema(("Score", ColumnType.WholeNumber));
        IReadOnlyList<IMorphAction> actions =
        [
            FilterAction.Create("Score", FilterOperator.GreaterThan, ComparisonType.Number, "40").Value,
        ];

        // Act
        using LazyTransformer transformer = LazyTransformer.Create(
            source,
            schema,
            actions,
            specs => new FilterRowIndexer(rowIndexer, sourceColumnCount: 1, specs));
        FilterRowIndexer indexer = transformer.FilterRowIndexer.Should().BeOfType<FilterRowIndexer>().Subject;
        await indexer.BuildIndexAsync(CancellationToken.None);

        // Assert — "40.5" falls back to a double comparison and still matches
        transformer.TotalRows.Should().Be(2);
        transformer[0, 0].Should().Be("40.5");
        transformer[1, 0].Should().Be("41");
    }
}

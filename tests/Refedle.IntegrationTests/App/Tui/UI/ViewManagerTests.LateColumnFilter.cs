using System.Globalization;
using AwesomeAssertions;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Types;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using Terminal.Gui.Views;

namespace Refedle.IntegrationTests.App.Tui.UI;

// Filters on a JSON Lines column that first appears after the rows of the initial schema.
public sealed partial class ViewManagerTests
{
    [Fact]
    public async Task SwitchToJsonLinesTableView_WithFilterOnLateColumn_ShowsMatchedRowsBeforeAndAfterRefinement()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        RowIndexer indexer = BuildLateColumnIndexer();
        TaskRecordingFilterScanRunner runner = new();
        using ItemCountHarness harness = new(indexer.FilePath, DataFormat.JsonLines, indexer, runner, CreateLateFilter());

        // Act
        JsonLinesTableView view = await ShowLateColumnTableAsync(harness, indexer, "id");

        // Assert
        GetItemCountText(harness.Window).Should().Be("10 items");
        ReadFirstColumn(view).Should().Equal(LateOnlyMatchedIds);

        // Act
        Refine(harness, "id", "late");

        // Assert
        GetItemCountText(harness.Window).Should().Be("10 items");
        ReadFirstColumn(view).Should().Equal(LateOnlyMatchedIds);
        view.Table.Should().NotBeNull().And.Subject.As<ITableSource>().ColumnNames[^1].Should().Be("late (text)");
        ReadLastColumn(view).Should().Equal(LateOnlyMatchedIds);
        runner.Tasks().Should().ContainSingle();
    }

    [Fact]
    public async Task SwitchToJsonLinesTableView_WithFiltersOnKnownAndLateColumns_ShowsMatchedRowsBeforeAndAfterRefinement()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        RowIndexer indexer = BuildLateColumnIndexer();
        TaskRecordingFilterScanRunner runner = new();
        using ItemCountHarness harness = new(
            indexer.FilePath, DataFormat.JsonLines, indexer, runner,
            FilterAction.Create("col1", FilterOperator.Equals, ComparisonType.Text, "keep").Value);
        harness.State.AddMorphAction(CreateLateFilter());

        // Act
        JsonLinesTableView view = await ShowLateColumnTableAsync(harness, indexer, "id", "col1");

        // Assert
        GetItemCountText(harness.Window).Should().Be("5 items");
        ReadFirstColumn(view).Should().Equal(CombinedMatchedIds);

        // Act
        Refine(harness, "id", "col1", "late");

        // Assert
        GetItemCountText(harness.Window).Should().Be("5 items");
        ReadFirstColumn(view).Should().Equal(CombinedMatchedIds);
        view.Table.Should().NotBeNull().And.Subject.As<ITableSource>().ColumnNames[^1].Should().Be("late (text)");
        ReadLastColumn(view).Should().Equal(CombinedMatchedIds);
        runner.Tasks().Should().ContainSingle();
    }

    [Fact]
    public async Task SwitchToJsonLinesTableView_WithFilterOnColumnAbsentFromFile_ShowsNoRowsBeforeAndAfterRefinement()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        RowIndexer indexer = BuildLateColumnIndexer();
        TaskRecordingFilterScanRunner runner = new();
        using ItemCountHarness harness = new(
            indexer.FilePath, DataFormat.JsonLines, indexer, runner,
            FilterAction.Create("ghost", FilterOperator.GreaterThan, ComparisonType.Number, "290").Value);

        // Act
        JsonLinesTableView view = await ShowLateColumnTableAsync(harness, indexer, "id");

        // Assert
        GetItemCountText(harness.Window).Should().Be("0 items");
        ReadFirstColumn(view).Should().BeEmpty();

        // Act
        Refine(harness, "id", "col1", "late");

        // Assert
        GetItemCountText(harness.Window).Should().Be("0 items");
        ReadFirstColumn(view).Should().BeEmpty();
        runner.Tasks().Should().ContainSingle();
    }

    private static readonly IReadOnlyList<string> LateOnlyMatchedIds = IdRange(291, 10);

    // The rows that satisfy both "col1" and "late"; each filter alone also matches other rows.
    private static readonly IReadOnlyList<string> CombinedMatchedIds = IdRange(291, 5);

    private static IReadOnlyList<string> IdRange(int first, int count) =>
        [.. Enumerable.Range(first, count).Select(static id => id.ToString(CultureInfo.InvariantCulture))];

    private static FilterAction CreateLateFilter() =>
        FilterAction.Create("late", FilterOperator.GreaterThan, ComparisonType.Number, "290").Value;

    // Rows 1-300; "col1" is "keep" in rows 281-295, and "late" equals the id from row 251.
    private static string BuildLateColumnRows() =>
        string.Concat(Enumerable.Range(1, 300).Select(static id =>
        {
            string col1 = id is > 280 and <= 295 ? "keep" : "drop";
            string late = id > 250 ? $",\"late\":{id}" : string.Empty;
            return $"{{\"id\":{id},\"col1\":\"{col1}\"{late}}}\n";
        }));

    private RowIndexer BuildLateColumnIndexer()
    {
        RowIndexer indexer = new(_tempFiles.Create(".jsonl", BuildLateColumnRows()));
        indexer.BuildIndex();
        return indexer;
    }

    private static async Task<JsonLinesTableView> ShowLateColumnTableAsync(
        ItemCountHarness harness, RowIndexer indexer, params string[] initialColumns)
    {
        harness.ViewManager.SwitchToJsonLinesTableView(indexer, CreateJsonLinesSchema(initialColumns));
        await harness.Queue.RunUntilAsync(() => GetItemCountText(harness.Window) is not null);
        return harness.ViewManager.GetCurrentView().Should().BeOfType<JsonLinesTableView>().Subject;
    }

    private static void Refine(ItemCountHarness harness, params string[] columns)
    {
        harness.State.OnSchemaRefined.Should().NotBeNull();
        harness.State.OnSchemaRefined(CreateJsonLinesSchema(columns));
    }

    private static IEnumerable<string?> ReadFirstColumn(JsonLinesTableView view) => ReadColumn(view, 0);

    private static IEnumerable<string?> ReadLastColumn(JsonLinesTableView view) =>
        ReadColumn(view, view.Table.Should().NotBeNull().And.Subject.As<ITableSource>().Columns - 1);

    private static IEnumerable<string?> ReadColumn(JsonLinesTableView view, int column)
    {
        ITableSource table = view.Table.Should().NotBeNull().And.Subject.As<ITableSource>();
        return [.. Enumerable.Range(0, table.Rows).Select(row => table[row, column].ToString())];
    }
}

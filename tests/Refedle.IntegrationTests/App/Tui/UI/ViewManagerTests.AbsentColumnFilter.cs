using System.Text;
using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI.Views;
using Refedle.App.Tui.Workers;
using Refedle.Engine.IO.Csv;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Types;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using Terminal.Gui.Views;

namespace Refedle.IntegrationTests.App.Tui.UI;

// Filters on a column that does not exist at that point in the action stack.
public sealed partial class ViewManagerTests
{
    [Fact]
    public async Task SwitchToCsvTable_WithFilterOnColumnAbsentFromFile_ShowsNoRows()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        DataRowIndexer indexer = BuildCsvIndexer(_tempFiles.Create(".csv", "col1\na\nb\n"));
        using ItemCountHarness harness = new(
            indexer.FilePath, DataFormat.Csv, indexer, new FilterIndexingRunner(),
            FilterAction.Create("ghost", FilterOperator.NotEquals, ComparisonType.Text, "a").Value);

        // Act
        harness.ViewManager.SwitchToCsvTable(indexer, CreateItemCountSchema(DataFormat.Csv));
        await harness.Queue.RunUntilAsync(() => GetItemCountText(harness.Window) is not null);

        // Assert
        GetItemCountText(harness.Window).Should().Be("0 items");
        ReadRowCount(harness).Should().Be(0);
    }

    [Fact]
    public async Task SwitchToJsonLinesTableView_WithFilterOnNameBeforeRename_ShowsNoRowsBeforeAndAfterRefinement()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        string filePath = _tempFiles.Create(".jsonl", "{\"col1\": \"a\"}\n{\"col1\": \"b\"}\n");
        CompletedStubRowIndexer indexer = new(filePath, 2);
        using ItemCountHarness harness = new(filePath, DataFormat.JsonLines, indexer, new FilterIndexingRunner(), filter: null);
        harness.State.AddMorphAction(new RenameColumnAction { OldName = "col1", NewName = "renamed" });
        harness.State.AddMorphAction(CreateColumnFilter("a"));

        // Act
        harness.ViewManager.SwitchToJsonLinesTableView(indexer, CreateItemCountSchema(DataFormat.JsonLines));
        await harness.Queue.RunUntilAsync(() => GetItemCountText(harness.Window) is not null);

        // Assert
        GetItemCountText(harness.Window).Should().Be("0 items");
        ReadRowCount(harness).Should().Be(0);

        // Act
        Refine(harness, "col1", "late");

        // Assert
        GetItemCountText(harness.Window).Should().Be("0 items");
        ReadRowCount(harness).Should().Be(0);
    }

    [Fact]
    public void SwitchToFocusedTable_WithFilterOnDeletedColumn_ShowsNoRows()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        TableSchema schema = new()
        {
            SourceFormat = DataFormat.JsonArray,
            Columns = [new ColumnSchema { Name = "name", Type = ColumnType.Text }],
        };
        DrillDownState drillDown = new(
            [new FocusedTableRow(Encoding.UTF8.GetBytes("{\"name\":\"Alice\"}"), "[0]")],
            schema,
            ViewMode.JsonArrayTree,
            KeyPath: [],
            ActionStack:
            [
                new DeleteColumnAction { ColumnName = "name" },
                FilterAction.Create("name", FilterOperator.Equals, ComparisonType.Text, "Alice").Value,
            ]);
        using ItemCountHarness harness = new(
            _tempFiles.Create(".json", "[]"), DataFormat.JsonArray, new CompletedStubRowIndexer(string.Empty, 0),
            new FilterIndexingRunner(), filter: null);
        harness.State.EnterFocusedTable(drillDown);

        // Act
        harness.ViewManager.SwitchToFocusedTable(drillDown);

        // Assert
        FocusedTableView view = harness.ViewManager.GetCurrentView().Should().BeOfType<FocusedTableView>().Subject;
        view.Table.Should().NotBeNull().And.Subject.As<ITableSource>().Rows.Should().Be(0);
    }

    // The item count label is not refreshed by a schema refinement, so the table itself is read.
    private static int ReadRowCount(ItemCountHarness harness) =>
        harness.ViewManager.GetCurrentView().Should().BeAssignableTo<TableView>().Subject
            .Table.Should().NotBeNull().And.Subject.As<ITableSource>().Rows;
}

using System.Text;
using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.App.Tui.Workers;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonObject;
using Refedle.Engine.Models;
using Refedle.Engine.Types;
using Refedle.TestHelpers.App.Tui;
using Refedle.TestHelpers.App.Tui.UI;
using Refedle.TestHelpers.App.Tui.Workers.Schema;
using Terminal.Gui.App;
using Terminal.Gui.Views;
using JsonArrayRowIndexer = Refedle.Engine.IO.JsonArray.RowIndexer;
using JsonLinesRowIndexer = Refedle.Engine.IO.JsonLines.RowIndexer;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed partial class ViewManagerTests
{
    [Fact]
    public async Task ReturnFromDrillDown_AfterDrillDownFromJsonLinesTable_RestoresJsonLinesTree()
    {
        // Arrange
        string filePath = _tempFiles.Create(".jsonl", "{\"user\":{\"name\":\"Alice\"}}\n");
        JsonLinesRowIndexer indexer = new(filePath);
        indexer.BuildIndex();
        TableSchema schema = new()
        {
            SourceFormat = DataFormat.JsonLines,
            Columns = [new ColumnSchema { Name = "user", Type = ColumnType.Text }],
        };
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        state.StartNewFile(filePath);
        state.BeginIndexedTreeLoad(indexer);
        state.CompleteJsonLinesSchemaScan(schema);
        using Window window = new();
        ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
        using ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), action => action(), TestUiDispatch.Inline);
        viewManager.SwitchToJsonLinesTableView(indexer, schema);
        FullAggregationDrillDownRequest request = new(
            DataFormat.JsonLines,
            [new KeyPathSegment("user", KeyPathSegmentKind.Key)],
            InitialActionStack: []);
        await viewManager.FullAggregationDrillDownAsync(request, state.Cts.Token);

        // Act
        viewManager.ReturnFromDrillDown();

        // Assert
        state.CurrentMode.Should().Be(ViewMode.JsonLinesTree);
        state.GetDrillDownOrNull().Should().BeNull();
        viewManager.GetCurrentView().Should().BeOfType<JsonLinesTreeView>();
    }

    [Fact]
    public async Task ReturnFromDrillDown_AfterDrillDownFromFocusedTable_RestoresJsonLinesTree()
    {
        // Arrange
        string filePath = _tempFiles.Create(".jsonl", "{\"user\":{\"name\":\"Alice\"}}\n");
        JsonLinesRowIndexer indexer = new(filePath);
        indexer.BuildIndex();
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        state.StartNewFile(filePath);
        state.BeginIndexedTreeLoad(indexer);
        state.EnterJsonLinesTree();
        using Window window = new();
        ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
        using ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), action => action(), TestUiDispatch.Inline);
        viewManager.SwitchToJsonLinesTree(indexer);
        FullAggregationDrillDownRequest request = new(
            DataFormat.JsonLines,
            [new KeyPathSegment("user", KeyPathSegmentKind.Key)],
            InitialActionStack: []);
        await viewManager.FullAggregationDrillDownAsync(request, state.Cts.Token);
        state.CurrentMode.Should().Be(ViewMode.FocusedTable);
        DrillDownState first = state.GetDrillDownOrNull().Should().BeOfType<DrillDownState>().Which;
        await viewManager.FullAggregationDrillDownAsync(request, state.Cts.Token);
        state.CurrentMode.Should().Be(ViewMode.FocusedTable);
        state.GetDrillDownOrNull().Should().BeOfType<DrillDownState>()
            .Which.Should().NotBeSameAs(first);

        // Act
        viewManager.ReturnFromDrillDown();

        // Assert
        state.CurrentMode.Should().Be(ViewMode.JsonLinesTree);
        state.GetDrillDownOrNull().Should().BeNull();
        viewManager.GetCurrentView().Should().BeOfType<JsonLinesTreeView>();
    }

    [Fact]
    public async Task ReturnFromDrillDown_AfterDrillDownFromErrorViewWithJsonArray_RestoresJsonArrayTree()
    {
        // Arrange
        string filePath = _tempFiles.Create(".json", "[{\"user\":{\"name\":\"Alice\"}}]");
        JsonArrayRowIndexer indexer = new(filePath);
        indexer.BuildIndex();
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        state.StartNewFile(filePath);
        state.BeginIndexedTreeLoad(indexer);
        state.EnterJsonArrayTree();
        using Window window = new();
        ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
        using ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), action => action(), TestUiDispatch.Inline);
        viewManager.SwitchToJsonArrayTree(indexer);
        viewManager.ShowError("error");
        FullAggregationDrillDownRequest request = new(
            DataFormat.JsonArray,
            [new KeyPathSegment("user", KeyPathSegmentKind.Key)],
            InitialActionStack: []);
        await viewManager.FullAggregationDrillDownAsync(request, state.Cts.Token);

        // Act
        viewManager.ReturnFromDrillDown();

        // Assert
        state.CurrentMode.Should().Be(ViewMode.JsonArrayTree);
        state.GetDrillDownOrNull().Should().BeNull();
        viewManager.GetCurrentView().Should().BeOfType<JsonArrayTreeView>();
    }

    [Fact]
    public void ReturnFromDrillDown_AfterDrillDownFromErrorViewWithJsonObject_RestoresJsonObjectTree()
    {
        // Arrange
        IReadOnlyList<JsonObjectEntry> entries =
        [
            new JsonObjectEntry("orders", Encoding.UTF8.GetBytes("[{\"id\":\"A1\"}]")),
        ];
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        state.StartNewFile("test.json");
        state.BeginJsonObjectLoad();
        state.EnterJsonObjectTree(entries);
        using Window window = new();
        ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
        using ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), action => action(), TestUiDispatch.Inline);
        viewManager.SwitchToJsonObjectTree(entries);
        viewManager.ShowError("error");
        viewManager.DrillDown(new SingleDrillDownRequest(
            DataFormat.JsonObject,
            entries[0].Value,
            [new KeyPathSegment("orders", KeyPathSegmentKind.Key)],
            InitialActionStack: []));

        // Act
        viewManager.ReturnFromDrillDown();

        // Assert
        state.CurrentMode.Should().Be(ViewMode.JsonObjectTree);
        state.GetDrillDownOrNull().Should().BeNull();
        viewManager.GetCurrentView().Should().BeOfType<JsonObjectTreeView>();
    }
}

using System.Collections.Concurrent;
using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.App.Tui.Workers;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Types;
using Refedle.TestHelpers.App.Tui;
using Refedle.TestHelpers.App.Tui.UI;
using Refedle.TestHelpers.App.Tui.Workers.Schema;
using Terminal.Gui.App;
using Terminal.Gui.Views;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed partial class ViewManagerTests
{
    [Fact]
    public async Task CancelDrillDownScan_StartedFromJsonLinesTree_RebuildsTreeAndKeepsBreadcrumb()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        IReadOnlyList<KeyPathSegment> keyPath = [new KeyPathSegment("user", KeyPathSegmentKind.Key)];
        fixture.ViewManager.UpdateBreadcrumb(keyPath, collapseIndices: false);
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.ViewManager.CancelDrillDownScan();

        // Assert
        fixture.ViewManager.GetCurrentView().Should().BeOfType<JsonLinesTreeView>();
        fixture.State.CurrentMode.Should().Be(ViewMode.JsonLinesTree);
        fixture.State.CurrentKeyPath.Should().Equal(keyPath);
        fixture.ViewManager.IsDrillDownScanRunning.Should().BeFalse();

        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task CancelDrillDownScan_StartedFromJsonArrayTree_RebuildsJsonArrayTree()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Engine.IO.JsonArray.RowIndexer indexer = new(_tempFiles.Create(".json", "[{\"id\":1}]"));
        indexer.BuildIndex();
        fixture.State.BeginIndexedTreeLoad(indexer);
        fixture.State.EnterJsonArrayTree();
        fixture.ViewManager.SwitchToJsonArrayTree(indexer);
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.ViewManager.CancelDrillDownScan();

        // Assert
        fixture.ViewManager.GetCurrentView().Should().BeOfType<JsonArrayTreeView>();

        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task CancelDrillDownScan_StartedFromJsonLinesTable_RebuildsTable()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        TableSchema schema = new()
        {
            SourceFormat = DataFormat.JsonLines,
            Columns = [new ColumnSchema { Name = "user", Type = ColumnType.Text }],
        };

        fixture.State.CompleteJsonLinesSchemaScan(schema);
        fixture.ViewManager.SwitchToJsonLinesTableView(
            fixture.State.RowIndexer ?? throw new InvalidOperationException("The fixture has no row indexer."), schema);
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.ViewManager.CancelDrillDownScan();

        // Assert
        fixture.ViewManager.GetCurrentView().Should().BeOfType<JsonLinesTableView>();
        fixture.State.CurrentMode.Should().Be(ViewMode.JsonLinesTable);

        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task CancelDrillDownScan_StartedFromFocusedTable_KeepsDrillDownSession()
    {
        // Arrange — the session carries an action the cancel must keep
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task firstScan = fixture.StartScanAsync("user");
        fixture.ResumeScan(0);
        await firstScan;
        fixture.State.AddDrillDownAction(new RenameColumnAction { OldName = "name", NewName = "label" });
        fixture.State.TryGetDrillDown(out DrillDownState? drillDownBefore);
        Task secondScan = fixture.StartScanAsync("user");

        // Act
        fixture.ViewManager.CancelDrillDownScan();

        // Assert
        fixture.ViewManager.GetCurrentView().Should().BeOfType<FocusedTableView>()
            .Which.Table.Should().NotBeNull().And.Subject.As<PagedTableSource>().ColumnNames.Should().Contain("label (text)");
        fixture.State.TryGetDrillDown(out DrillDownState? drillDownAfter);
        drillDownAfter.Should().BeSameAs(drillDownBefore);

        fixture.ResumeScan(1);
        await secondScan;
    }

    [Fact]
    public async Task CancelDrillDownScan_StartedWhileErrorIsShown_ShowsPlaceholder()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        fixture.ViewManager.ShowError("broken");
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.ViewManager.CancelDrillDownScan();

        // Assert
        fixture.ViewManager.GetCurrentView().Should().BeOfType<PlaceholderView>();
        fixture.State.CurrentMode.Should().Be(ViewMode.PlaceholderView);

        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task CancelDrillDownScan_WhileScanIsPending_LeavesFileSessionTokenActive()
    {
        // Arrange — indexing and other work of the file session observe this token
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        CancellationToken sessionToken = fixture.State.Cts.Token;
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.ViewManager.CancelDrillDownScan();
        fixture.ResumeScan();
        await scan;

        // Assert
        sessionToken.IsCancellationRequested.Should().BeFalse();
        fixture.ViewManager.GetCurrentView().Should().BeOfType<JsonLinesTreeView>();
    }

    [Fact]
    public async Task CancelDrillDownScan_WithoutPendingScan_KeepsCurrentView()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Terminal.Gui.ViewBase.View? viewBefore = fixture.ViewManager.GetCurrentView();

        // Act
        fixture.ViewManager.CancelDrillDownScan();

        // Assert
        fixture.ViewManager.GetCurrentView().Should().BeSameAs(viewBefore);
    }

    [Theory]
    [InlineData("user")]
    [InlineData("missing")]
    public async Task CancelDrillDownScan_BeforeQueuedResultRuns_IgnoresResult(string key)
    {
        // Arrange — the scan has already succeeded or failed; only its result callback is pending
        string filePath = _tempFiles.Create(".jsonl", "{\"user\":{\"name\":\"Alice\"}}\n");
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        state.StartNewFile(filePath);
        using Window window = new();
        ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
        ConcurrentQueue<Action> queued = new();
        using ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), queued.Enqueue, TestUiDispatch.Through(queued.Enqueue));
        Task scan = viewManager.FullAggregationDrillDownAsync(new FullAggregationDrillDownRequest(
            DataFormat.JsonLines, [new KeyPathSegment(key, KeyPathSegmentKind.Key)], InitialActionStack: []), state.Cts.Token).AsTask();
        DequeueQueued(queued)();
        await scan;
        Action handleResult = DequeueQueued(queued);
        viewManager.CancelDrillDownScan();
        Terminal.Gui.ViewBase.View? restoredView = viewManager.GetCurrentView();

        // Act
        handleResult();

        // Assert
        viewManager.GetCurrentView().Should().BeSameAs(restoredView);
        state.CurrentMode.Should().Be(ViewMode.FileSelection);
        state.GetDrillDownOrNull().Should().BeNull();
    }

    [Fact]
    public async Task CancelDrillDownScan_BeforeQueuedExceptionIsHandled_ShowsNothing()
    {
        // Arrange — the scan has already thrown; its UI-thread handling is still pending
        string filePath = _tempFiles.Create(".jsonl", "{\"user\":{\"name\":\"Alice\"}}\n");
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        state.StartNewFile(filePath);
        using Window window = new();
        ModeController modeController = new(
            state,
            action => action(),
            _ => throw new InvalidOperationException("scan broke"),
            TestSchemaScannerFactories.JsonLines);
        List<Action> queued = [];
        using ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), queued.Add, TestUiDispatch.Through(queued.Add));
        Task scan = viewManager.FullAggregationDrillDownAsync(new FullAggregationDrillDownRequest(
            DataFormat.JsonLines, [new KeyPathSegment("user", KeyPathSegmentKind.Key)], InitialActionStack: []), state.Cts.Token).AsTask();
        queued[0]();
        await scan;
        viewManager.CancelDrillDownScan();
        Terminal.Gui.ViewBase.View? restoredView = viewManager.GetCurrentView();

        // Act
        queued[1]();
        Func<Task> act = () => scan;

        // Assert
        await act.Should().NotThrowAsync();
        viewManager.GetCurrentView().Should().BeSameAs(restoredView);
        state.CurrentMode.Should().Be(ViewMode.FileSelection);
    }

    [Fact]
    public async Task CancelDrillDownScan_ThenStartingAnotherScan_IsNotAffectedByCanceledScanEnding()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task canceledScan = fixture.StartScanAsync("user");
        fixture.ViewManager.CancelDrillDownScan();
        Task nextScan = fixture.StartScanAsync("user");

        // Act
        fixture.ResumeScan(0);
        await canceledScan;
        bool nextStillRunning = fixture.ViewManager.IsDrillDownScanRunning;
        Terminal.Gui.ViewBase.View? viewWhileNextPending = fixture.ViewManager.GetCurrentView();
        fixture.ResumeScan(1);
        await nextScan;

        // Assert
        nextStillRunning.Should().BeTrue();
        viewWhileNextPending.Should().BeOfType<LoadingView>();
        fixture.ViewManager.GetCurrentView().Should().BeOfType<FocusedTableView>();
    }

    [Theory]
    [InlineData("user", "bs:Back")]
    [InlineData("missing", "t:Tree/Table")]
    public async Task FullAggregationDrillDownAsync_WhenScanSucceedsOrFails_RestoresUsualHints(
        string key,
        string expectedHint)
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync(key);
        List<string> hintsDuringScan = fixture.GetStatusBarHints();

        // Act
        fixture.ResumeScan();
        await scan;

        // Assert
        hintsDuringScan.Should().Equal("q:Quit", "bs:Back");
        fixture.GetStatusBarHints().Should().Contain(["o:Open", "?:Help", expectedHint]);
    }

    [Fact]
    public async Task CancelDrillDownScan_WhileScanIsPending_RestoresUsualHints()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        List<string> hintsBeforeScan = fixture.GetStatusBarHints();
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.ViewManager.CancelDrillDownScan();

        // Assert
        fixture.GetStatusBarHints().Should().Equal(hintsBeforeScan);

        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task FullAggregationDrillDownAsync_WhenScanIsCanceledByAnotherSession_RefreshesReplacingViewHints()
    {
        // Arrange — the view replacing the loading view draws its hints while the scan is still pending
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync("user");
        await fixture.State.Cts.CancelAsync();
        fixture.ViewManager.SwitchToFileSelection();

        // Act
        fixture.ResumeScan();
        Func<Task> act = () => scan;

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        fixture.GetStatusBarHints().Should().Contain(["o:Open", "?:Help"]);
    }

    private static Action DequeueQueued(ConcurrentQueue<Action> queued) =>
        queued.TryDequeue(out Action? callback)
            ? callback
            : throw new InvalidOperationException("No UI callback is queued.");
}

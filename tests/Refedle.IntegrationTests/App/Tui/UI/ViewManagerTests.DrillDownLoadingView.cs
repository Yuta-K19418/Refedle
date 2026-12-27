using System.Collections.Concurrent;
using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.App.Tui.Workers;
using Refedle.Engine.IO.DrillDown;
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
    public async Task FullAggregationDrillDownAsync_WhileScanIsPending_ShowsLoadingViewWithoutChangingMode()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);

        // Act
        Task scan = fixture.StartScanAsync("user");

        // Assert
        LoadingView loadingView = fixture.ViewManager.GetCurrentView().Should().BeOfType<LoadingView>().Subject;
        loadingView.SubViews.OfType<Label>().Should().ContainSingle().Which.Text.Should().Be("Scanning…");
        fixture.State.CurrentMode.Should().Be(ViewMode.JsonLinesTree);

        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task FullAggregationDrillDownAsync_WhileScanIsPending_RemovesTreeMenuHintFromStatusBar()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        List<string> treeHints = fixture.GetStatusBarHints();

        // Act
        Task scan = fixture.StartScanAsync("user");

        // Assert
        treeHints.Should().Contain("x:Menu");
        fixture.GetStatusBarHints().Should().NotContain("x:Menu");

        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task FullAggregationDrillDownAsync_WhileScanIsPending_HidesItemCountLabel()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        string? textBeforeScan = GetItemCountText(fixture.Window);

        // Act
        Task scan = fixture.StartScanAsync("user");

        // Assert
        textBeforeScan.Should().Be("1 items");
        GetItemCountText(fixture.Window).Should().BeNull();

        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task FullAggregationDrillDownAsync_WhenScanCompletes_ShowsFocusedTableRowCount()
    {
        // Arrange — one of the three lines has no "user", so the result and the file differ in count
        using PendingDrillDownScanFixture fixture = new(
            _tempFiles,
            content: "{\"user\":{\"name\":\"Alice\"}}\n{\"other\":1}\n{\"user\":{\"name\":\"Bob\"}}\n");
        string? textBeforeScan = GetItemCountText(fixture.Window);
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.ResumeScan();
        await scan;

        // Assert
        textBeforeScan.Should().Be("3 items");
        fixture.ViewManager.GetCurrentView().Should().BeOfType<FocusedTableView>();
        GetItemCountText(fixture.Window).Should().Be("2 items");
    }

    [Fact]
    public async Task ReturnFromDrillDown_AfterScanThroughLoadingView_RestoresOriginalTree()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync("user");
        fixture.ResumeScan();
        await scan;
        ViewMode? previousMode = fixture.State.GetDrillDownOrNull()?.PreviousMode;

        // Act
        fixture.ViewManager.ReturnFromDrillDown();

        // Assert
        previousMode.Should().Be(ViewMode.JsonLinesTree);
        fixture.State.CurrentMode.Should().Be(ViewMode.JsonLinesTree);
        fixture.ViewManager.GetCurrentView().Should().BeOfType<JsonLinesTreeView>();
    }

    [Fact]
    public async Task FullAggregationDrillDownAsync_WhenScanIsCanceled_KeepsCurrentViewAndThrows()
    {
        // Arrange — the view shown after cancellation stands for whatever replaced the session
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync("user");
        await fixture.State.Cts.CancelAsync();
        fixture.ViewManager.SwitchToFileSelection();
        Terminal.Gui.ViewBase.View? viewBeforeScanEnds = fixture.ViewManager.GetCurrentView();

        // Act
        fixture.ResumeScan();
        Func<Task> act = () => scan;

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        fixture.ViewManager.GetCurrentView().Should().BeSameAs(viewBeforeScanEnds);
    }

    [Fact]
    public async Task FullAggregationDrillDownAsync_WhenScanThrows_ShowsErrorOnUiThreadWithoutRethrowing()
    {
        // Arrange — the failing ModeController invoke stands in for any unexpected scan exception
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
        FullAggregationDrillDownRequest request = new(
            DataFormat.JsonLines,
            [new KeyPathSegment("user", KeyPathSegmentKind.Key)],
            InitialActionStack: []);

        // Act — the scan starts once the loading view is shown
        Task scan = viewManager.FullAggregationDrillDownAsync(request, state.Cts.Token).AsTask();
        queued.Should().ContainSingle();
        scan.IsCompleted.Should().BeFalse();
        viewManager.GetCurrentView().Should().BeNull();
        queued[0]();
        viewManager.GetCurrentView().Should().BeOfType<LoadingView>();
        viewManager.IsDrillDownScanRunning.Should().BeTrue();
        await scan;

        // Assert — the caller gets no exception to show a second time; the error is queued behind the loading view
        queued.Should().HaveCount(2);
        queued[1]();
        viewManager.IsDrillDownScanRunning.Should().BeFalse();
        viewManager.GetCurrentView().Should().BeOfType<PlaceholderView>().Which.Text.Should().Be("scan broke");
        state.CurrentMode.Should().Be(ViewMode.PlaceholderView);
        await scan;
    }

    [Fact]
    public async Task FullAggregationDrillDownAsync_WhenViewManagerDisposedBeforeLoadingViewIsShown_DoesNotStartScanOrSwapView()
    {
        // Arrange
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
        ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), queued.Add, TestUiDispatch.Through(queued.Add));
        FullAggregationDrillDownRequest request = new(
            DataFormat.JsonLines,
            [new KeyPathSegment("user", KeyPathSegmentKind.Key)],
            InitialActionStack: []);
        Task scan = viewManager.FullAggregationDrillDownAsync(request, state.Cts.Token).AsTask();
        viewManager.Dispose();

        // Act
        Action act = () => queued.ForEach(callback => callback());

        // Assert — the scan never ran, so nothing was queued after the loading view
        act.Should().NotThrow();
        await scan;
        queued.Should().ContainSingle();
        viewManager.GetCurrentView().Should().BeNull();
        state.CurrentMode.Should().Be(ViewMode.FileSelection);
    }

    [Fact]
    public async Task FullAggregationDrillDownAsync_WhenScanThrows_RestoresUsualHints()
    {
        // Arrange
        string filePath = _tempFiles.Create(".jsonl", "{\"user\":{\"name\":\"Alice\"}}\n");
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        state.StartNewFile(filePath);
        using Window window = new();
        using StatusBar statusBar = new();
        window.Add(statusBar);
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
        List<string> hintsDuringScan = [.. statusBar.SubViews.OfType<Shortcut>().Select(s => s.HelpText)];
        await scan;

        // Act
        queued[1]();

        // Assert
        hintsDuringScan.Should().Equal("q:Quit", "bs:Back");
        statusBar.SubViews.OfType<Shortcut>().Select(s => s.HelpText)
            .Should().Contain(["o:Open", "?:Help"]).And.NotContain("bs:Back");
    }

    [Fact]
    public async Task FullAggregationDrillDownAsync_WhenExceptionMessageIsEmpty_ShowsFallbackErrorAndEndsScan()
    {
        // Arrange
        string filePath = _tempFiles.Create(".jsonl", "{\"user\":{\"name\":\"Alice\"}}\n");
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        state.StartNewFile(filePath);
        using Window window = new();
        ModeController modeController = new(
            state,
            action => action(),
            _ => throw new InvalidOperationException(string.Empty),
            TestSchemaScannerFactories.JsonLines);
        using ViewManager viewManager = new(
            window, state, modeController, new FilterIndexingRunner(), action => action(), TestUiDispatch.Inline);

        // Act
        await viewManager.FullAggregationDrillDownAsync(new FullAggregationDrillDownRequest(
            DataFormat.JsonLines, [new KeyPathSegment("user", KeyPathSegmentKind.Key)], InitialActionStack: []), state.Cts.Token);

        // Assert
        viewManager.IsDrillDownScanRunning.Should().BeFalse();
        viewManager.GetCurrentView().Should().BeOfType<PlaceholderView>()
            .Which.Text.Should().Be("The DrillDown scan failed (InvalidOperationException).");
    }

    [Fact]
    public async Task FullAggregationDrillDownAsync_AfterFailedScan_NextScanKeepsItsLoadingView()
    {
        // Arrange — the first scan fails, the second one stays pending
        string filePath = _tempFiles.Create(".jsonl", "{\"user\":{\"name\":\"Alice\"}}\n");
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        state.StartNewFile(filePath);
        using Window window = new();
        List<Action> heldReads = [];
        TaskCompletionSource heldRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Queue<Action<Action>> readBehaviours = new(
            [
                _ => throw new InvalidOperationException("scan broke"),
                read =>
                {
                    heldReads.Add(read);
                    heldRead.SetResult();
                },
            ]);
        ModeController modeController = new(
            state,
            action => action(),
            TestUiDispatch.Through(read => readBehaviours.Dequeue()(read)),
            TestSchemaScannerFactories.JsonLines);
        ConcurrentQueue<Action> queued = new();
        using ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), queued.Enqueue, TestUiDispatch.Through(queued.Enqueue));
        FullAggregationDrillDownRequest request = new(
            DataFormat.JsonLines, [new KeyPathSegment("user", KeyPathSegmentKind.Key)], InitialActionStack: []);
        Task failedScan = viewManager.FullAggregationDrillDownAsync(request, state.Cts.Token).AsTask();
        RunAll(queued);
        await failedScan;
        Task nextScan = viewManager.FullAggregationDrillDownAsync(request, state.Cts.Token).AsTask();

        // Act — everything still owed to the UI thread runs: the failed scan's end, then the next scan's start
        RunAll(queued);
        await heldRead.Task;

        // Assert — the failed scan's task carries no exception for a caller to show again
        failedScan.IsCompletedSuccessfully.Should().BeTrue();
        nextScan.IsCompleted.Should().BeFalse();
        viewManager.GetCurrentView().Should().BeOfType<LoadingView>();
        viewManager.IsDrillDownScanRunning.Should().BeTrue();

        heldReads.Single()();
        await nextScan;
    }

    private static void RunAll(ConcurrentQueue<Action> queued)
    {
        while (queued.TryDequeue(out Action? callback))
        {
            callback();
        }
    }

    [Fact]
    public async Task IsDrillDownScanRunning_FromStartUntilScanResumes_ReturnsTrue()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        bool runningBeforeScan = fixture.ViewManager.IsDrillDownScanRunning;

        // Act
        Task scan = fixture.StartScanAsync("user");

        // Assert
        runningBeforeScan.Should().BeFalse();
        fixture.ViewManager.IsDrillDownScanRunning.Should().BeTrue();

        fixture.ResumeScan();
        await scan;
    }

    [Theory]
    [InlineData("user")]
    [InlineData("missing")]
    public async Task IsDrillDownScanRunning_AfterScanSucceedsOrFails_ReturnsFalse(string key)
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync(key);

        // Act
        fixture.ResumeScan();
        await scan;

        // Assert
        fixture.ViewManager.IsDrillDownScanRunning.Should().BeFalse();
    }

    [Fact]
    public async Task IsDrillDownScanRunning_AfterScanIsCanceled_ReturnsFalse()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync("user");
        await fixture.State.Cts.CancelAsync();

        // Act
        fixture.ResumeScan();
        Func<Task> act = () => scan;

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        fixture.ViewManager.IsDrillDownScanRunning.Should().BeFalse();
    }

    [Fact]
    public async Task Dispose_WhileDrillDownScanIsPending_EndsScanAndIgnoresResult()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.ViewManager.Dispose();
        bool runningAfterDispose = fixture.ViewManager.IsDrillDownScanRunning;
        fixture.ResumeScan();
        Func<Task> act = () => scan;

        // Assert
        runningAfterDispose.Should().BeFalse();
        await act.Should().NotThrowAsync();
        fixture.State.CurrentMode.Should().Be(ViewMode.JsonLinesTree);
        fixture.State.TryGetDrillDown(out _).Should().BeFalse();
    }

    [Fact]
    public async Task IsDrillDownScanRunning_WhenOlderScanEndsWhileNewerIsPending_StaysTrueUntilNewerEnds()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task olderScan = fixture.StartScanAsync("user");
        Task newerScan = fixture.StartScanAsync("user");

        // Act
        fixture.ResumeScan(0);
        await olderScan;
        bool runningAfterOlderScan = fixture.ViewManager.IsDrillDownScanRunning;
        fixture.ResumeScan(1);
        await newerScan;

        // Assert
        runningAfterOlderScan.Should().BeTrue();
        fixture.ViewManager.IsDrillDownScanRunning.Should().BeFalse();
    }
}

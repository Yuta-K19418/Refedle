using System.Collections.Concurrent;
using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.Workers;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Types;
using Refedle.TestHelpers.App.Tui;
using Refedle.TestHelpers.App.Tui.UI;
using Refedle.TestHelpers.App.Tui.Workers.Schema;
using Terminal.Gui.App;
using Terminal.Gui.Views;
using static Refedle.IntegrationTests.App.Tui.UI.PlaceholderViewText;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed partial class ViewManagerTests
{
    [Fact]
    public async Task FullAggregationDrillDownAsync_WhenErrorShownBeforeScannerRuns_CancelsScanAndKeepsErrorView()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync("user");

        fixture.ViewManager.ShowError("indexing failed");
        Terminal.Gui.ViewBase.View? errorView = fixture.ViewManager.GetCurrentView();
        List<string> errorHints = fixture.GetStatusBarHints();

        // Act
        fixture.ResumeScan();
        await scan;

        // Assert
        fixture.ViewManager.GetCurrentView().Should().BeSameAs(errorView);
        PlaceholderTextOrNull(errorView).Should().Be("indexing failed");
        fixture.State.CurrentMode.Should().Be(ViewMode.PlaceholderView);
        fixture.State.TryGetDrillDown(out _).Should().BeFalse();
        fixture.GetStatusBarHints().Should().Equal(errorHints);
    }

    [Fact]
    public async Task ShowError_BeforeQueuedScanExceptionIsHandled_KeepsErrorViewAndHints()
    {
        // Arrange — the scan has already thrown; its UI-thread handling is still pending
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
        await scan;
        viewManager.ShowError("indexing failed");
        Terminal.Gui.ViewBase.View? errorView = viewManager.GetCurrentView();
        List<string> errorHints = [.. statusBar.SubViews.OfType<Shortcut>().Select(s => s.HelpText)];

        // Act
        queued[1]();

        // Assert
        viewManager.GetCurrentView().Should().BeSameAs(errorView);
        PlaceholderTextOrNull(errorView).Should().Be("indexing failed");
        state.CurrentMode.Should().Be(ViewMode.PlaceholderView);
        statusBar.SubViews.OfType<Shortcut>().Select(s => s.HelpText).Should().Equal(errorHints);
    }

    [Theory]
    [InlineData("user")]
    [InlineData("missing")]
    public async Task ShowError_BeforeQueuedScanResultRuns_KeepsErrorView(string key)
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
        viewManager.ShowError("indexing failed");

        // Act
        handleResult();

        // Assert
        PlaceholderTextOrNull(viewManager.GetCurrentView()).Should().Be("indexing failed");
        state.GetDrillDownOrNull().Should().BeNull();
    }

    [Fact]
    public async Task ShowError_WhileDrillDownScanIsPending_EndsPendingStateAndRestoresIdleHints()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.ViewManager.ShowError("indexing failed");

        // Assert
        fixture.ViewManager.IsDrillDownScanRunning.Should().BeFalse();
        fixture.GetStatusBarHints().Should().Contain("o:Open").And.NotContain("bs:Back");

        fixture.ResumeScan();
        await scan;
    }
}

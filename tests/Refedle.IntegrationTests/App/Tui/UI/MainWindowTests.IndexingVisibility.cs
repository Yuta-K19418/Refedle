using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.Engine.IO;
using Refedle.TestHelpers.IO;
using Terminal.Gui.Input;
using Terminal.Gui.Views;
using static Refedle.IntegrationTests.App.Tui.UI.PlaceholderViewText;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed partial class MainWindowTests
{
    // Reports progress and ends only when told, so the test controls what the overlay sees.
    private sealed class ManualRowIndexer : IRowIndexer
    {
        public long BytesRead => 0;
        public long FileSize => 100;
        public string FilePath => "manual.jsonl";
        public long TotalRows => 0;
        public bool IsIndexingCompleted => IndexingStatus is not IndexingRunning;
        public IndexingStatus IndexingStatus { get; private set; } = new IndexingRunning();

        public event Action? FirstCheckpointReached
        {
            add { }
            remove { }
        }

        public event Action<long, long>? ProgressChanged;

        public event Action? BuildIndexCompleted;

        public void RaiseProgressChanged(long bytesRead) => ProgressChanged?.Invoke(bytesRead, FileSize);

        public void End(IndexingStatus status)
        {
            IndexingStatus = status;
            BuildIndexCompleted?.Invoke();
        }

        public void BuildIndex(CancellationToken ct = default) { }

        public (long byteOffset, int rowOffset) GetCheckPoint(long targetRow) => (0, 0);
    }

    private static Label GetIndexingOverlayLabel(MainWindow window) =>
        window.SubViews.OfType<Label>().Single(static l => l.Text.StartsWith(" Indexing…", StringComparison.Ordinal));

    // A JSON Object tree whose array node can be drilled into, with indexer's overlay shown over it.
    private static async Task<LivePumpTestSession<MainWindowContext>> StartIndexingOverArrayTreeAsync(
        TempFile file, ManualRowIndexer indexer)
    {
        File.WriteAllText(file.Path, "{\"items\":[{\"a\":1}]}");
        TaskCompletionSource treeShown = new(TaskCreationOptions.RunContinuationsAsynchronously);
        LivePumpTestSession<MainWindowContext> session = await LivePumpTestSession.StartAsync(app =>
        {
            AppState state = new();
            MainWindow mainWindow = new(app, state);
            mainWindow.SubscribeKeyHandler();
            app.Iteration += (_, _) => SignalWhenTreeShown(state, treeShown);
            mainWindow.ScheduleStartupLoad(new TuiStartupOptions(file.Path, null));
            return (mainWindow, new MainWindowContext(state, mainWindow));
        });
        await treeShown.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await session.InvokeAsync((app, ctx) =>
        {
            ctx.Window.StartIndexing(indexer);
            ModalKeys.SendOnceOnTop(app, ctx.Window, Key.Enter);
            return Task.CompletedTask;
        });
        return session;
    }

    private static Task DrillIntoArrayAsync(LivePumpTestSession<MainWindowContext> session) =>
        session.InvokeAsync((app, _) =>
        {
            app.Keyboard.RaiseKeyDownEvent(Key.CursorDown);
            app.Keyboard.RaiseKeyDownEvent(Key.X);
            return Task.CompletedTask;
        });

    private static Task EndIndexingAsync(
        LivePumpTestSession<MainWindowContext> session, ManualRowIndexer indexer, IndexingStatus status) =>
        session.InvokeAsync((_, _) =>
        {
            indexer.End(status);
            return Task.CompletedTask;
        });

    private static List<string> GetIndexingOverlayTexts(MainWindow window) =>
        [.. window.SubViews.OfType<Label>()
            .Select(static l => l.Text)
            .Where(static t => t.StartsWith(" Indexing…", StringComparison.Ordinal))];

    private static string? GetPlaceholderText(MainWindow window) =>
        window.SubViews.SelectMany(static v => v.SubViews)
            .Select(PlaceholderTextOrNull)
            .SingleOrDefault(static t => t is not null);

    [Fact]
    public async Task IndexingOverlay_WhenIndexingCompletesWhileHidden_IsNotShownBackOnTree()
    {
        // Arrange
        using TempFile file = TempFile.ReservePath(".json");
        ManualRowIndexer indexer = new();
        await using LivePumpTestSession<MainWindowContext> session = await StartIndexingOverArrayTreeAsync(file, indexer);
        await DrillIntoArrayAsync(session);

        // Act
        await EndIndexingAsync(session, indexer, new IndexingSucceeded());
        (ViewMode mode, List<string> overlays) = await session.InvokeAsync((app, ctx) =>
        {
            app.Keyboard.RaiseKeyDownEvent(Key.Backspace);
            return Task.FromResult((ctx.State.CurrentMode, GetIndexingOverlayTexts(ctx.Window)));
        });

        // Assert
        mode.Should().Be(ViewMode.JsonObjectTree);
        overlays.Should().BeEmpty();
    }

    [Fact]
    public async Task IndexingOverlay_WhenIndexingFailsWhileHidden_ShowsErrorScreen()
    {
        // Arrange
        using TempFile file = TempFile.ReservePath(".json");
        ManualRowIndexer indexer = new();
        await using LivePumpTestSession<MainWindowContext> session = await StartIndexingOverArrayTreeAsync(file, indexer);
        await DrillIntoArrayAsync(session);

        // Act
        await EndIndexingAsync(session, indexer, new IndexingFailed(new IOException("disk gone")));
        (string? error, List<string> overlays) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((GetPlaceholderText(ctx.Window), GetIndexingOverlayTexts(ctx.Window))));

        // Assert
        error.Should().Be("Error building row index: disk gone");
        overlays.Should().BeEmpty();
    }

    [Fact]
    public async Task StartIndexing_WhenIndexingFails_ShowsNoItemCountOnErrorScreen()
    {
        // Arrange
        ManualRowIndexer indexer = new();
        await using LivePumpTestSession<MainWindowContext> session = await LivePumpTestSession.StartAsync(app =>
        {
            AppState state = new();
            MainWindow mainWindow = new(app, state);
            return (mainWindow, new MainWindowContext(state, mainWindow));
        });
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.State.BeginIndexedTreeLoad(indexer);
            ctx.Window.StartIndexing(indexer);
            return Task.CompletedTask;
        });

        // Act
        await EndIndexingAsync(session, indexer, new IndexingFailed(new IOException("disk gone")));
        (string? error, string? itemCount) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((GetPlaceholderText(ctx.Window), ViewManagerTests.GetItemCountText(ctx.Window))));

        // Assert
        error.Should().Be("Error building row index: disk gone");
        itemCount.Should().BeNull();
    }

    [Fact]
    public async Task IndexingOverlay_OnDrillDownTableThenBackToTree_IsHiddenThenShownWithLatestProgress()
    {
        // Arrange
        using TempFile file = TempFile.ReservePath(".json");
        ManualRowIndexer indexer = new();
        await using LivePumpTestSession<MainWindowContext> session = await StartIndexingOverArrayTreeAsync(file, indexer);

        // Act — drill into the array, let indexing advance while hidden, then go back
        (bool visibleOnTable, ViewMode mode) = await session.InvokeAsync((app, ctx) =>
        {
            app.Keyboard.RaiseKeyDownEvent(Key.CursorDown);
            app.Keyboard.RaiseKeyDownEvent(Key.X);
            return Task.FromResult((GetIndexingOverlayLabel(ctx.Window).Visible, ctx.State.CurrentMode));
        });
        await session.InvokeAsync((_, _) =>
        {
            indexer.RaiseProgressChanged(70);
            return Task.CompletedTask;
        });
        (bool visibleOnTree, string text) = await session.InvokeAsync((app, ctx) =>
        {
            app.Keyboard.RaiseKeyDownEvent(Key.Backspace);
            Label label = GetIndexingOverlayLabel(ctx.Window);
            return Task.FromResult((label.Visible, label.Text));
        });

        // Assert
        mode.Should().Be(ViewMode.FocusedTable);
        visibleOnTable.Should().BeFalse();
        visibleOnTree.Should().BeTrue();
        text.Should().Contain("70%");
    }

    private static void SignalWhenTreeShown(AppState state, TaskCompletionSource treeShown)
    {
        if (state.CurrentMode == ViewMode.JsonObjectTree)
        {
            treeShown.TrySetResult();
        }
    }
}

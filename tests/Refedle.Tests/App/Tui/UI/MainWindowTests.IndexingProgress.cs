using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine.IO;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Refedle.Tests.App.Tui.UI;

public sealed partial class MainWindowTests
{
    private const long OneGb = 1_073_741_824L;

    private sealed class ProgressIndexer(long bytesRead, long fileSize) : IRowIndexer
    {
        public long BytesRead { get; } = bytesRead;
        public long FileSize { get; } = fileSize;
        public string FilePath => "test.csv";
        public long TotalRows => 0;
        public bool IsIndexingCompleted => false;
        public IndexingStatus IndexingStatus { get; set; } = new IndexingRunning();

        public event Action? FirstCheckpointReached
        {
            add { }
            remove { }
        }

        public event Action<long, long>? ProgressChanged;
        public event Action? BuildIndexCompleted;

        public void RaiseProgressChanged(long bytesRead, long fileSize) => ProgressChanged?.Invoke(bytesRead, fileSize);

        public void RaiseBuildIndexCompleted() => BuildIndexCompleted?.Invoke();

        public void BuildIndex(CancellationToken ct = default) { }

        public (long byteOffset, int rowOffset) GetCheckPoint(long targetRow) => (0, 0);
    }

    private static Label GetIndexingLabel(MainWindow mainWindow) =>
        mainWindow.SubViews.OfType<Label>().Single(l => l.Text.StartsWith(" Indexing…", StringComparison.Ordinal));

    private static IEnumerable<View> GetDescendants(View view) =>
        view.SubViews.SelectMany(static subView => GetDescendants(subView).Prepend(subView));

    [Fact]
    public void StartIndexing_WithProgress_ShowsOverlayWithInitialProgressText()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        app.StopAfterFirstIteration = true;
        app.Begin(mainWindow);

        // Act
        mainWindow.StartIndexing(new ProgressIndexer(1_288_490_189L, 2_147_483_648L));

        // Assert
        mainWindow.SubViews.OfType<SpinnerView>().Should().ContainSingle();
        GetIndexingLabel(mainWindow).Text.Should().Be(" Indexing… 60%  1.2GB / 2.0GB");
    }

    [Fact]
    public void ProgressChanged_WhenIndexerRaisesProgress_UpdatesOverlayText()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        app.StopAfterFirstIteration = true;
        app.Begin(mainWindow);
        ProgressIndexer indexer = new(0L, OneGb);
        mainWindow.StartIndexing(indexer);

        // Act
        indexer.RaiseProgressChanged(OneGb / 2, OneGb);

        // Assert
        GetIndexingLabel(mainWindow).Text.Should().Be(" Indexing… 50%  512.0MB / 1.0GB");
    }

    [Fact]
    public void StartIndexing_WithProgress_PlacesOverlayOneRowAboveStatusBarOneColumnInsideStatusBarRightEdge()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        app.StopAfterFirstIteration = true;
        app.Begin(mainWindow);

        // Act
        mainWindow.StartIndexing(new ProgressIndexer(OneGb, 2 * OneGb));
        app.LayoutAndDraw();

        // Assert
        StatusBar statusBar = mainWindow.SubViews.OfType<StatusBar>().Single();
        SpinnerView spinner = mainWindow.SubViews.OfType<SpinnerView>().Single();
        Label label = GetIndexingLabel(mainWindow);
        spinner.Frame.Y.Should().Be(statusBar.Frame.Y - 1);
        label.Frame.Y.Should().Be(statusBar.Frame.Y - 1);
        label.Frame.Right.Should().Be(statusBar.Frame.Right - 1);
    }

    [Fact]
    public void BuildIndexCompleted_WithOverlayShown_RemovesAndDisposesSpinnerAndLabel()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        app.StopAfterFirstIteration = true;
        app.Begin(mainWindow);
        ProgressIndexer indexer = new(OneGb, 2 * OneGb);
        mainWindow.StartIndexing(indexer);
        SpinnerView spinner = mainWindow.SubViews.OfType<SpinnerView>().Single();
        Label label = GetIndexingLabel(mainWindow);
        bool spinnerDisposed = false;
        bool labelDisposed = false;
        spinner.Disposing += (_, _) => spinnerDisposed = true;
        label.Disposing += (_, _) => labelDisposed = true;

        // Act
        indexer.RaiseBuildIndexCompleted();

        // Assert
        mainWindow.SubViews.Should().NotContain(spinner);
        mainWindow.SubViews.Should().NotContain(label);
        spinnerDisposed.Should().BeTrue();
        labelDisposed.Should().BeTrue();
    }

    [Fact]
    public void StopCurrentIndexing_WithOverlayShown_RemovesSpinnerAndLabel()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        app.StopAfterFirstIteration = true;
        app.Begin(mainWindow);
        mainWindow.StartIndexing(new ProgressIndexer(OneGb, 2 * OneGb));

        // Act
        mainWindow.StopCurrentIndexing();

        // Assert
        mainWindow.SubViews.OfType<SpinnerView>().Should().BeEmpty();
        mainWindow.SubViews.OfType<Label>()
            .Where(l => l.Text.StartsWith(" Indexing…", StringComparison.Ordinal))
            .Should().BeEmpty();
    }

    [Fact]
    public void ProgressChanged_WhenPreviousIndexerNotificationIsQueuedBeforeSwitch_DoesNotOverwriteNewIndexerText()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        ProgressIndexer previous = new(0L, OneGb);
        ProgressIndexer current = new(0L, 2 * OneGb);
        mainWindow.StartIndexing(previous);
        previous.RaiseProgressChanged(OneGb / 2, OneGb);
        mainWindow.StartIndexing(current);
        Label labelBefore = GetIndexingLabel(mainWindow);
        string textBefore = labelBefore.Text;

        // Act
        app.StopAfterFirstIteration = true;
        app.Run(mainWindow);

        // Assert
        Label labelAfter = GetIndexingLabel(mainWindow);
        labelAfter.Should().BeSameAs(labelBefore);
        labelAfter.Text.Should().Be(textBefore);
    }

    [Fact]
    public void BuildIndexCompleted_WhenPreviousIndexerNotificationIsQueuedBeforeSwitch_KeepsNewIndexerOverlayShown()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        ProgressIndexer previous = new(0L, OneGb);
        ProgressIndexer current = new(0L, 2 * OneGb);
        mainWindow.StartIndexing(previous);
        previous.RaiseBuildIndexCompleted();
        mainWindow.StartIndexing(current);
        Label labelBefore = GetIndexingLabel(mainWindow);

        // Act
        app.StopAfterFirstIteration = true;
        app.Run(mainWindow);

        // Assert
        mainWindow.SubViews.OfType<SpinnerView>().Should().ContainSingle();
        Label labelAfter = GetIndexingLabel(mainWindow);
        labelAfter.Should().BeSameAs(labelBefore);
    }

    [Fact]
    public void BuildIndexCompleted_WhenNotificationIsQueuedBeforeStopAndNewIndexerStarted_KeepsNewIndexerOverlayShown()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        ProgressIndexer stopped = new(0L, OneGb);
        ProgressIndexer current = new(0L, 2 * OneGb);
        mainWindow.StartIndexing(stopped);
        stopped.RaiseBuildIndexCompleted();
        mainWindow.StopCurrentIndexing();
        mainWindow.StartIndexing(current);
        Label labelBefore = GetIndexingLabel(mainWindow);

        // Act
        app.StopAfterFirstIteration = true;
        app.Run(mainWindow);

        // Assert
        mainWindow.SubViews.OfType<SpinnerView>().Should().ContainSingle();
        Label labelAfter = GetIndexingLabel(mainWindow);
        labelAfter.Should().BeSameAs(labelBefore);
    }

    [Fact]
    public void BuildIndexCompleted_WithIndexingFailure_ShowsErrorScreen()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        app.StopAfterFirstIteration = true;
        app.Begin(mainWindow);
        ProgressIndexer indexer = new(0L, OneGb) { IndexingStatus = new IndexingFailed(new IOException("boom")) };

        // Act
        mainWindow.StartIndexing(indexer);
        indexer.RaiseBuildIndexCompleted();

        // Assert
        state.CurrentMode.Should().Be(ViewMode.PlaceholderView);
        GetDescendants(mainWindow).OfType<PlaceholderView>().Should().ContainSingle()
            .Which.Text.Should().Be("Error building row index: boom");
        GetDescendants(mainWindow).OfType<SpinnerView>().Should().BeEmpty();
    }

    [Fact]
    public void BuildIndexCompleted_WithoutIndexingFailure_DoesNotShowErrorScreen()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        app.StopAfterFirstIteration = true;
        app.Begin(mainWindow);
        ProgressIndexer indexer = new(0L, OneGb) { IndexingStatus = new IndexingSucceeded() };
        mainWindow.StartIndexing(indexer);
        ViewMode modeBefore = state.CurrentMode;

        // Act
        indexer.RaiseBuildIndexCompleted();

        // Assert
        state.CurrentMode.Should().Be(modeBefore);
        GetDescendants(mainWindow).OfType<PlaceholderView>().Should().BeEmpty();
    }

    [Fact]
    public void BuildIndexCompleted_WhenFailedIndexerNotificationIsQueuedBeforeSwitch_DoesNotShowErrorScreen()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        ProgressIndexer previous = new(0L, OneGb) { IndexingStatus = new IndexingFailed(new IOException("boom")) };
        ProgressIndexer current = new(0L, 2 * OneGb);
        mainWindow.StartIndexing(previous);
        previous.RaiseBuildIndexCompleted();
        mainWindow.StartIndexing(current);
        ViewMode modeBefore = state.CurrentMode;

        // Act
        app.StopAfterFirstIteration = true;
        app.Run(mainWindow);

        // Assert
        state.CurrentMode.Should().Be(modeBefore);
        GetDescendants(mainWindow).OfType<PlaceholderView>().Should().BeEmpty();
        GetDescendants(mainWindow).OfType<SpinnerView>().Should().ContainSingle();
    }

    [Fact]
    public void BuildIndexCompleted_WithFailureAfterNewFileSelected_DoesNotShowErrorScreen()
    {
        // Arrange — the new file's session is installed without starting its indexer,
        // so the failed indexer's notification arrives after the session was replaced.
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        app.StopAfterFirstIteration = true;
        app.Begin(mainWindow);
        ProgressIndexer indexer = new(0L, OneGb) { IndexingStatus = new IndexingFailed(new IOException("boom")) };

        // Act
        mainWindow.StartIndexing(indexer);
        state.StartNewFile("b.csv");
        ViewMode modeBefore = state.CurrentMode;
        indexer.RaiseBuildIndexCompleted();

        // Assert
        state.CurrentMode.Should().Be(modeBefore);
        GetDescendants(mainWindow).OfType<PlaceholderView>().Should().BeEmpty();
        GetDescendants(mainWindow).OfType<SpinnerView>().Should().BeEmpty();
    }
}

using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.Workers;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Types;
using Refedle.TestHelpers.App.Tui.UI;
using Refedle.TestHelpers.App.Tui.Workers.Schema;
using Refedle.TestHelpers.IO;
using Terminal.Gui.App;
using Terminal.Gui.Views;

namespace Refedle.IntegrationTests.App.Tui.UI;

/// <summary>
/// A ViewManager showing a JSON Lines tree and applying its UI work immediately, while the
/// ModeController's UI-thread read before each scan is held back, so a DrillDown stays
/// pending until resumed.
/// </summary>
internal sealed class PendingDrillDownScanFixture : IDisposable
{
    private readonly StatusBar _statusBar = new();
    // A scan can be started off the test thread (recipe replay), so access is locked.
    private readonly Lock _heldInvokesLock = new();
    private readonly List<Action> _heldInvokes = [];
    private readonly TaskCompletionSource _firstInvokeHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public PendingDrillDownScanFixture(
        TempFileCollection tempFiles,
        IFilterScanRunner? filterScanRunner = null,
        string content = "{\"user\":{\"name\":\"Alice\"}}\n")
    {
        string filePath = tempFiles.Create(".jsonl", content);
        Engine.IO.JsonLines.RowIndexer indexer = new(filePath);
        indexer.BuildIndex();
        State.StartNewFile(filePath);
        State.BeginIndexedTreeLoad(indexer);
        State.EnterJsonLinesTree();
        Window.Add(_statusBar);
        ModeController modeController = new(
            State, action => action(), TestUiDispatch.Through(Hold), TestSchemaScannerFactories.JsonLines);
        ViewManager = new ViewManager(
            Window, State, modeController, filterScanRunner ?? new FilterIndexingRunner(), action => action(), TestUiDispatch.Inline);
        ViewManager.SwitchToJsonLinesTree(indexer);
    }

    public IApplication App { get; } = TestAppFactory.Create();

    public AppState State { get; } = new();

    public Window Window { get; } = new();

    public ViewManager ViewManager { get; }

    public Task StartScanAsync(string key) =>
        ViewManager.FullAggregationDrillDownAsync(
            new FullAggregationDrillDownRequest(
                DataFormat.JsonLines,
                [new KeyPathSegment(key, KeyPathSegmentKind.Key)],
                InitialActionStack: []),
            State.Cts.Token).AsTask();

    /// <summary>
    /// Waits until a scan started off the test thread is pending. Fails if <paramref name="starter"/>
    /// ends first. The time limit only turns a lost notification into a failure instead of a hang.
    /// </summary>
    public async Task WaitForScanStartAsync(Task starter)
    {
        Task first = await Task.WhenAny(_firstInvokeHeld.Task, starter).WaitAsync(TimeSpan.FromSeconds(10));
        if (ReferenceEquals(first, starter))
        {
            await starter;
            throw new InvalidOperationException("No scan was started.");
        }
    }

    /// <summary>Lets the scan started <paramref name="scanIndex"/>-th proceed.</summary>
    public void ResumeScan(int scanIndex = 0)
    {
        Action held = GetHeldInvoke(scanIndex);
        held();
    }

    private void Hold(Action invoke)
    {
        lock (_heldInvokesLock)
        {
            _heldInvokes.Add(invoke);
        }

        _firstInvokeHeld.TrySetResult();
    }

    private Action GetHeldInvoke(int scanIndex)
    {
        lock (_heldInvokesLock)
        {
            return _heldInvokes[scanIndex];
        }
    }

    public List<string> GetStatusBarHints() => [.. _statusBar.SubViews.OfType<Shortcut>().Select(s => s.HelpText)];

    public void Dispose()
    {
        ViewManager.Dispose();
        Window.Dispose();
        _statusBar.Dispose();
        State.Dispose();
        App.Dispose();
    }
}

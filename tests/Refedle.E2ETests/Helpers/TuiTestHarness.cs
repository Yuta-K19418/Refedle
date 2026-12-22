using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Refedle.App.Tui.UI;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Drivers;

namespace Refedle.E2ETests.Helpers;

/// <summary>
/// Drives a Refedle TUI session against the ANSI driver, forced into its documented headless mode
/// (buffer-only I/O, no real console/tty calls) via <c>DisableRealDriverIO=1</c>, so tests can run
/// the real view/key-handling stack and poll rendered screen content.
/// </summary>
internal sealed class TuiTestHarness : IAsyncDisposable
{
    private const int Cols = 80;
    private const int Rows = 24;
    private static readonly TimeSpan _pollTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(5);

    private readonly IApplication _app;
    private readonly MainWindow _mainWindow;
    private readonly CancellationTokenSource _stopCts;
    private readonly Task<object?> _runTask;
    private readonly ConcurrentQueue<Action> _pendingInputs = new();
    private readonly ConcurrentQueue<UiRequest> _pendingReads = new();
    private int _iterationPumpAttached;

    private TuiTestHarness(
        IApplication app,
        MainWindow mainWindow,
        CancellationTokenSource stopCts,
        Task<object?> runTask)
    {
        _app = app;
        _mainWindow = mainWindow;
        _stopCts = stopCts;
        _runTask = runTask;
    }

    public MainWindow MainWindow => _mainWindow;

    /// <summary>
    /// Queues a key press for delivery on the TUI event loop's next iteration, where it is raised
    /// through <see cref="IApplication.Keyboard"/>. Iteration events fire from whichever run loop is
    /// currently pumping — including the nested loop of a modal dialog opened by an earlier key — so
    /// dialogs can be driven key by key; marshaling through <see cref="IApplication.Invoke(Action)"/>
    /// instead stalls once a key opens a modal dialog, because the nested run loop never drains the
    /// queued callback that would unblock the caller. Deliberately fire-and-forget: observe effects
    /// through <see cref="WaitForContentsAsync"/> or <see cref="CaptureAsync"/> instead — or, when
    /// asserting that a key changed nothing, through <see cref="WaitForInputProcessedAsync"/>
    /// followed by an immediate read, since a pre-key frame can show the same content.
    /// </summary>
    /// <param name="keyCode">The key to press, without modifiers unless required.</param>
    public void SendKey(KeyCode keyCode)
    {
        AttachIterationPump();
        _pendingInputs.Enqueue(() => _app.Keyboard.RaiseKeyDownEvent(keyCode));
    }

    /// <summary>
    /// Queues <paramref name="text"/> as a single paste, delivered through
    /// <see cref="IApplication.RaisePasteEvent(string)"/> on the same one-input-per-iteration
    /// channel as <see cref="SendKey"/>, so the focused view receives it as one change instead of
    /// one change per character. Use it where per-keystroke handling is costly, e.g. an absolute
    /// path entered into a file dialog's path field.
    /// </summary>
    /// <param name="text">The text to paste.</param>
    public void SendPaste(string text)
    {
        AttachIterationPump();
        _pendingInputs.Enqueue(() => _app.RaisePasteEvent(text));
    }

    /// <summary>
    /// Queues one <see cref="SendKey"/> call per character in <paramref name="text"/>, in order.
    /// Only covers plain ASCII characters. Uppercase letters are sent with
    /// <see cref="KeyCode.ShiftMask"/>, since a bare uppercase-letter <see cref="KeyCode"/> value
    /// collides with that letter's unshifted key code and would otherwise type lowercase.
    /// </summary>
    public void SendText(string text)
    {
        foreach (char c in text)
        {
            KeyCode keyCode = (KeyCode)c;
            if (char.IsUpper(c))
            {
                keyCode |= KeyCode.ShiftMask;
            }

            SendKey(keyCode);
        }
    }

    /// <summary>
    /// Queues a completion marker behind every input queued before this call and waits until the
    /// marker runs. The input queue delivers one input per run-loop iteration in FIFO order, so the
    /// marker runs in a strictly later iteration than the last queued key. Within one iteration the
    /// order is: <see cref="IApplication.Iteration"/> event (where queued inputs run), driver input,
    /// layout and drawing, then timeouts and <see cref="IApplication.Invoke(Action)"/> callbacks.
    /// <para>
    /// Guarantee: a read made after this returns sees the frame drawn for effects the key caused
    /// <em>synchronously</em> while it was handled. Effects deferred through <c>Invoke</c> or a timeout
    /// run after that iteration's drawing and may not be drawn yet; this barrier does not cover them.
    /// </para>
    /// <para>
    /// Preconditions: (a) the run loop has already drawn its first frame, because drawing is skipped
    /// while it waits for the ANSI startup gate; (b) the handlers of the earlier keys return without
    /// entering a nested loop. A key that opens a modal dialog does not satisfy (b): the nested loop can
    /// run the marker before that handler returns and before the outer iteration has drawn, so the
    /// marker cannot prove such a key finished. The barrier does work for keys sent to a dialog that is
    /// already open, since Iteration events keep firing in its nested loop.
    /// </para>
    /// Await this before an immediate read (e.g. <see cref="GetSelectedCellAsync"/> or
    /// <see cref="CaptureAsync"/>) when asserting that a key changed nothing: an unwaited read can land
    /// on a pre-key frame that shows the same content and would pass even if the key had never been
    /// processed. Throws <see cref="TimeoutException"/> after <see cref="_pollTimeout"/>.
    /// </summary>
    public async Task WaitForInputProcessedAsync()
    {
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        AttachIterationPump();
        _pendingInputs.Enqueue(() => completion.TrySetResult());

        using CancellationTokenSource timeoutCts = new(_pollTimeout);
        try
        {
            await completion.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
        {
            throw new TimeoutException($"Queued inputs were not processed within {_pollTimeout}.");
        }
    }

    /// <summary>
    /// Captures a single screen snapshot (one string per row) on the UI thread, without polling.
    /// </summary>
    public Task<string[]> CaptureAsync()
    {
        return ReadContentsAsync();
    }

    /// <summary>
    /// Reads the type name of the currently focused view on the UI thread. Diagnostic aid
    /// for key-driven tests whose view-level keys require focus.
    /// </summary>
    public Task<string?> ReadFocusedViewNameAsync()
    {
        return RequestUiReadAsync(() =>
            (_app.Navigation?.GetFocused() ?? _app.TopRunnableView?.MostFocused)?.GetType().FullName);
    }

    /// <summary>
    /// Finds the row/column of the top-left-most cell whose rendered attribute matches
    /// MorphTableView/MorphTreeView's selection highlight (black-on-white, the inverse of the
    /// default color scheme), or <see langword="null"/> if nothing is currently highlighted.
    /// The highlighted region always starts at this cell, so its position alone identifies which
    /// row (and, in a table, which column) is selected without polling.
    /// </summary>
    public Task<(int Row, int Col)?> GetSelectedCellAsync()
    {
        return RequestUiReadAsync(FindSelectedCell);
    }

    /// <summary>
    /// Polls <see cref="GetSelectedCellAsync"/> until it satisfies <paramref name="predicate"/>,
    /// or throws <see cref="TimeoutException"/> after <see cref="_pollTimeout"/>. Lets vim-key
    /// navigation tests assert the exact cursor position a key is expected to produce, rather
    /// than only the rendered viewport content.
    /// </summary>
    public Task<(int Row, int Col)?> WaitForSelectedCellAsync(Func<(int Row, int Col)?, bool> predicate)
    {
        return PollAsync(GetSelectedCellAsync, predicate, "Selected cell");
    }

    /// <summary>
    /// Waits for the TUI event loop to stop — e.g. after a 'q' quit key —
    /// within <see cref="_stopTimeout"/>.
    /// </summary>
    public async Task WaitForExitAsync()
    {
        using CancellationTokenSource timeoutCts = new(_stopTimeout);
        try
        {
            await _runTask.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
        {
            throw new TimeoutException($"The TUI event loop did not stop within {_stopTimeout}.");
        }
    }

    /// <summary>
    /// Creates the application, initializes it on the ANSI driver, fixes the screen to 80x24,
    /// subscribes key handling, and starts the real event loop — all on one dedicated background
    /// thread — so key handling, background indexing, and drawing all run for real.
    /// </summary>
    /// <remarks>
    /// Terminal.Gui records the thread that calls <c>Init</c> as its UI thread
    /// (<see cref="IApplication.MainThreadId"/>) and requires the event loop to be pumped from that
    /// same thread, so everything from <c>Init</c> onward runs on one dedicated worker thread.
    /// Despite its name,
    /// <see cref="IApplication.RunAsync(Terminal.Gui.App.IRunnable, CancellationToken, Func{Exception, bool}?)"/>
    /// also runs the whole blocking UI loop synchronously on the calling thread and only returns
    /// once stopped, so this whole sequence is dispatched via <c>Task.Run</c> to let the test drive
    /// it concurrently. Stopping goes through the cancellation token rather than a direct
    /// <c>RequestStop</c> call, since that is the mechanism the SDK itself uses to marshal a stop
    /// request onto the loop's own thread.
    /// </remarks>
    public static async Task<TuiTestHarness> StartAsync()
    {
        // Forces Terminal.Gui's own documented headless mode instead of relying on its
        // auto-detection, which is not guaranteed to agree across 3-OS CI runners.
        string? previousDisableRealDriverIO = Environment.GetEnvironmentVariable("DisableRealDriverIO");
        Environment.SetEnvironmentVariable("DisableRealDriverIO", "1");

        TaskCompletionSource<(IApplication App, MainWindow MainWindow)> ready = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationTokenSource stopCts = new();

        // The worker owns app/mainWindow disposal and DisableRealDriverIO restoration, and only
        // after RunAsync has actually returned — never the caller — so neither races the loop
        // thread. TuiApplication.Create() itself is inside the outer try so that even a failure
        // there still completes `ready` with the exception instead of hanging StartAsync forever.
        Task<object?> runTask = Task.Run(() =>
        {
            try
            {
                (IApplication? app, MainWindow? mainWindow) = TuiApplication.Create();
                try
                {
                    app.Init(DriverRegistry.Names.ANSI);
                    IDriver driver = app.Driver
                        ?? throw new InvalidOperationException("IApplication.Driver was not set after Init.");
                    driver.SetScreenSize(Cols, Rows);
                    mainWindow.SubscribeKeyHandler();
                    ready.SetResult((app, mainWindow));

                    return app.RunAsync(mainWindow, stopCts.Token, errorHandler: null);
                }
                finally
                {
                    try
                    {
                        mainWindow.Dispose();
                    }
                    finally
                    {
                        app.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                ready.TrySetException(ex);
                throw;
            }
            finally
            {
                Environment.SetEnvironmentVariable("DisableRealDriverIO", previousDisableRealDriverIO);
            }
        });

        try
        {
            (IApplication? app, MainWindow? mainWindow) = await ready.Task.ConfigureAwait(false);
            return new TuiTestHarness(app, mainWindow, stopCts, runTask);
        }
        catch
        {
            stopCts.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Polls the rendered screen (as one string per row) until some row contains every one of
    /// <paramref name="requiredSubstrings"/>, or throws <see cref="TimeoutException"/> after
    /// <see cref="_pollTimeout"/>. Background indexing completes asynchronously, so callers must
    /// not assert immediately.
    /// </summary>
    public Task<string[]> WaitForContentsAsync(params string[] requiredSubstrings)
    {
        ArgumentOutOfRangeException.ThrowIfZero(requiredSubstrings.Length);

        return WaitForConditionAsync(
            lines => ContainsAllSubstrings(lines, requiredSubstrings),
            $"Screen content containing [{string.Join(", ", requiredSubstrings)}]");
    }

    /// <summary>
    /// Polls the rendered screen (as one string per row) until <paramref name="predicate"/>
    /// returns <see langword="true"/>, or throws <see cref="TimeoutException"/> after
    /// <see cref="_pollTimeout"/>. Use this instead of a fixed delay when the awaited transition
    /// isn't expressible as "some row contains this substring" — e.g. a header or value that
    /// disappears rather than appears, as <see cref="WaitForContentsAsync"/> can only wait for
    /// substrings to show up, not for them to be gone.
    /// </summary>
    public Task<string[]> WaitForConditionAsync(Func<string[], bool> predicate, string description)
    {
        return PollAsync(ReadContentsAsync, predicate, description);
    }

    private static bool ContainsAllSubstrings(string[] lines, string[] requiredSubstrings)
    {
        return lines.Any(line => requiredSubstrings.All(substring => line.Contains(substring, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Shared polling loop backing <see cref="WaitForConditionAsync"/> and
    /// <see cref="WaitForSelectedCellAsync"/>: repeatedly awaits <paramref name="read"/> until
    /// <paramref name="predicate"/> is satisfied, or throws <see cref="TimeoutException"/> after
    /// <see cref="_pollTimeout"/>.
    /// </summary>
    private static async Task<T> PollAsync<T>(Func<Task<T>> read, Func<T, bool> predicate, string description)
    {
        using CancellationTokenSource timeoutCts = new(_pollTimeout);
        try
        {
            T? value = await read().WaitAsync(timeoutCts.Token).ConfigureAwait(false);
            while (!predicate(value))
            {
                await Task.Delay(_pollInterval, timeoutCts.Token).ConfigureAwait(false);
                value = await read().WaitAsync(timeoutCts.Token).ConfigureAwait(false);
            }

            return value;
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
        {
            throw new TimeoutException($"{description} did not satisfy the condition within {_pollTimeout}.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stopCts.CancelAsync().ConfigureAwait(false);

        // Cancel and wait only. The worker task (see StartAsync) owns app/mainWindow disposal
        // and DisableRealDriverIO restoration in its own finally, once RunAsync actually returns,
        // so this side never races a loop thread that may still be running.
        using CancellationTokenSource timeoutCts = new(_stopTimeout);
        try
        {
            await _runTask.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"TUI event loop did not stop within {_stopTimeout} after cancellation; the worker thread still owns cleanup.");
        }

        _stopCts.Dispose();
    }

    /// <summary>
    /// Captures a screen snapshot from inside an iteration callback so the read happens on the UI
    /// thread instead of racing its draw calls. Iteration events also fire while a modal dialog's
    /// nested run loop is pumping, so snapshots work with dialogs open.
    /// </summary>
    private Task<string[]> ReadContentsAsync()
    {
        return RequestUiReadAsync(CaptureContents);
    }

    /// <summary>
    /// Queues a read of UI-thread state for execution on the next iteration of whichever run loop
    /// is currently pumping, and returns a task that completes with its result.
    /// </summary>
    private Task<T> RequestUiReadAsync<T>(Func<T> read)
    {
        TaskCompletionSource<T> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        AttachIterationPump();
        _pendingReads.Enqueue(new UiRequest<T>(read, completion));
        return completion.Task;
    }

    /// <summary>
    /// Subscribes the iteration pump exactly once. Iteration events are the delivery channel for
    /// both queued inputs (keys and pastes) and queued UI-state reads; the event-add is thread-safe, so racing the
    /// first loop iterations is harmless (the pump simply picks the queue up one iteration later).
    /// </summary>
    private void AttachIterationPump()
    {
        if (Interlocked.Exchange(ref _iterationPumpAttached, 1) == 1)
        {
            return;
        }

        _app.Iteration += (_, _) => PumpQueuedWork();
    }

    private void PumpQueuedWork()
    {
        // Deliver at most one input (key or paste) per iteration: an input that opens a modal dialog
        // blocks here inside a nested run loop, and spacing inputs one iteration apart keeps each
        // dialog step observable before the next input arrives.
        if (_pendingInputs.TryDequeue(out Action? input))
        {
            input();
        }

        while (_pendingReads.TryDequeue(out UiRequest? request))
        {
            request.Complete();
        }
    }

    private abstract class UiRequest
    {
        public abstract void Complete();
    }

    private sealed class UiRequest<T>(Func<T> read, TaskCompletionSource<T> completion) : UiRequest
    {
        [SuppressMessage(
            "Design",
            "CA1031:Do not catch general exception types",
            Justification = "Marshals any exception from the UI-thread read back to the awaiting caller via TaskCompletionSource.")]
        public override void Complete()
        {
            try
            {
                completion.TrySetResult(read());
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        }
    }

    private string[] CaptureContents()
    {
        IDriver driver = _app.Driver ?? throw new InvalidOperationException("IApplication.Driver was not set after Init.");
        Cell[,] contents = driver.Contents ?? throw new InvalidOperationException("IDriver.Contents was not initialized.");
        int rows = contents.GetLength(0);
        int cols = contents.GetLength(1);
        string[] lines = new string[rows];
        for (int row = 0; row < rows; row++)
        {
            StringBuilder builder = new(cols);
            for (int col = 0; col < cols; col++)
            {
                builder.Append(contents[row, col].Grapheme);
            }

            lines[row] = builder.ToString();
        }

        return lines;
    }

    /// <summary>
    /// Scans the driver's cell grid for the selection highlight (black-on-white) and returns the
    /// start of the first single contiguous highlighted span, in row-major order. A table's
    /// column header row uses the same black-on-white styling across every column, so it always
    /// renders as two or more separate spans (one per column, split by the unstyled border
    /// character between them); only the actual selected cell renders as exactly one span,
    /// whether that's one table column's width or a tree row's whole line.
    /// </summary>
    private (int Row, int Col)? FindSelectedCell()
    {
        IDriver driver = _app.Driver ?? throw new InvalidOperationException("IApplication.Driver was not set after Init.");
        Cell[,] contents = driver.Contents ?? throw new InvalidOperationException("IDriver.Contents was not initialized.");
        int rows = contents.GetLength(0);
        int cols = contents.GetLength(1);
        // Screen row 1 (inside the window border) is the file path bar, which is also
        // black-on-white across the whole row, so it is not a selection.
        for (int row = 2; row < rows; row++)
        {
            Terminal.Gui.Drawing.Attribute?[] attributes = [.. Enumerable.Range(0, cols).Select(col => contents[row, col].Attribute)];
            if (FindSingleHighlightStart(attributes) is { } col)
            {
                return (row, col);
            }
        }

        return null;
    }

    // Returns the start column of the row's highlighted span, or null unless there is exactly one.
    private static int? FindSingleHighlightStart(Terminal.Gui.Drawing.Attribute?[] attributes)
    {
        int spanCount = 0;
        int firstSpanCol = -1;
        bool inSpan = false;
        for (int col = 0; col < attributes.Length; col++)
        {
            bool isHighlighted = IsSelectionHighlight(attributes[col]);
            if (isHighlighted && !inSpan)
            {
                spanCount++;
                firstSpanCol = firstSpanCol < 0 ? col : firstSpanCol;
            }

            inSpan = isHighlighted;
        }

        return spanCount == 1 ? firstSpanCol : null;
    }

    private static bool IsSelectionHighlight(Terminal.Gui.Drawing.Attribute? attribute) =>
        attribute is { } value
        && value.Foreground == Terminal.Gui.Drawing.Color.Black
        && value.Background == Terminal.Gui.Drawing.Color.White;
}

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.App.Tui.UI.Views.Dialogs;
using Refedle.App.Tui.Workers;
using Refedle.Engine;
using Refedle.Engine.IO;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonObject;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Recipes;
using Refedle.Engine.Types;
using Refedle.TestHelpers.App.Tui;
using Refedle.TestHelpers.App.Tui.UI;
using Refedle.TestHelpers.App.Tui.Workers.Schema;
using Refedle.TestHelpers.IO;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;
using static Refedle.IntegrationTests.App.Tui.UI.PlaceholderViewText;
using static Refedle.IntegrationTests.App.Tui.UI.TestSchemas;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed class FileDialogHandlerTests : IDisposable
{
    private readonly TempFileCollection _tempFiles = new();

    private readonly string _jsonLinesFile;

    private readonly string _jsonObjectFile;

    private readonly string _csvFile;

    private readonly string _jsonArrayFile;

    private readonly string _unsupportedFile;

    public FileDialogHandlerTests()
    {
        // xUnit does not dispose a fixture whose constructor throws, so release the files created so far.
        try
        {
            _jsonLinesFile = _tempFiles.ReservePath(".jsonl");
            File.WriteAllText(_jsonLinesFile, "{\"id\":1}\n");

            _jsonObjectFile = _tempFiles.ReservePath(".json");
            File.WriteAllText(_jsonObjectFile, "{\"name\":\"test\",\"count\":42}");

            _csvFile = _tempFiles.ReservePath(".csv");
            File.WriteAllText(_csvFile, "header\ndata");

            _jsonArrayFile = _tempFiles.ReservePath(".json");
            File.WriteAllText(_jsonArrayFile, "[{\"id\":1}]");

            _unsupportedFile = _tempFiles.ReservePath(".txt");
            File.WriteAllText(_unsupportedFile, "not a data file");
        }
        catch
        {
            _tempFiles.Dispose();
            throw;
        }
    }

    public void Dispose() => _tempFiles.Dispose();

    /// <summary>
    /// Waits for the next <see cref="OpenDialog"/> to become the active runnable, then sets its
    /// <see cref="FileDialog.Path"/> and invokes <see cref="Command.Accept"/> on it — the same
    /// command a real "OK"/Enter acceptance raises — so tests can drive the real modal dialog
    /// opened by <see cref="FileDialogHandler.ShowAsync"/> instead of calling past it.
    /// </summary>
    private static void AcceptFirstOpenDialog(IApplication app, string path, int? targetIndex = null)
    {
        EventHandler<EventArgs<IApplication?>>? handler = null;
        handler = (_, _) =>
        {
            if (app.TopRunnableView is OpenDialog dialog)
            {
                dialog.Path = path;
                if (targetIndex is { } index)
                {
                    dialog.SubViews.OfType<OptionSelector>().Single().Value = index;
                }

                dialog.InvokeCommand(Command.Accept);
                app.Iteration -= handler;
            }
        };
        app.Iteration += handler;
    }

    /// <summary>Inspects the first open dialog when it becomes the active runnable view.</summary>
    private static void InspectFirstOpenDialog(IApplication app, Action<OpenDialog> inspect)
    {
        EventHandler<EventArgs<IApplication?>>? handler = null;
        handler = (_, _) =>
        {
            if (app.TopRunnableView is OpenDialog dialog)
            {
                inspect(dialog);
                app.Iteration -= handler;
            }
        };
        app.Iteration += handler;
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonLinesFile_SwitchesToTreeViewAfterFirstCheckpoint()
    {
        // Arrange
        IRowIndexer? capturedIndexer = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer =>
            {
                capturedIndexer = indexer;
                // Simulate indexing start
                Task.Run(() => indexer.BuildIndex());
            }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonLinesFile));
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.JsonLinesTree);
        viewType.Should().Be<JsonLinesTreeView>();
        capturedIndexer.Should().NotBeNull();
        capturedIndexer.TotalRows.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonObjectFile_ShowsLoadingViewUntilTreeIsReady()
    {
        // Arrange
        TaskCompletionSource scanGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await StartWithKeyHandlerAsync(scanGate.Task);

        // Act — the scan is held until the loading view has been read
        (Task<CancellationToken?> load, string? loadingText) = await session.InvokeAsync((_, ctx) =>
        {
            Task<CancellationToken?> started = ctx.Handler.HandleFileSelectedAsync(_jsonObjectFile);
            return Task.FromResult((started, GetLoadingText(ctx.ViewManager)));
        });
        scanGate.SetResult();
        await load;
        Type? viewType = await session.InvokeAsync((_, ctx) =>
            Task.FromResult(ctx.ViewManager.GetCurrentView()?.GetType()));

        // Assert
        loadingText.Should().Be("Loading…");
        viewType.Should().Be<JsonObjectTreeView>();
    }

    [Theory]
    [InlineData("csv", KeyCode.T)]
    [InlineData("csv", KeyCode.X)]
    [InlineData("csv", KeyCode.C)]
    [InlineData("csv", KeyCode.Backspace)]
    [InlineData("jsonl", KeyCode.T)]
    [InlineData("jsonl", KeyCode.X)]
    [InlineData("jsonl", KeyCode.C)]
    [InlineData("jsonl", KeyCode.Backspace)]
    [InlineData("drilldown", KeyCode.T)]
    [InlineData("drilldown", KeyCode.X)]
    [InlineData("drilldown", KeyCode.C)]
    [InlineData("drilldown", KeyCode.Backspace)]
    public async Task KeyDown_WhileJsonObjectIsLoading_KeepsLoadingViewThenShowsTree(string previousView, KeyCode key)
    {
        // Arrange
        TaskCompletionSource scanGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await StartWithKeyHandlerAsync(scanGate.Task);
        await ShowPreviousViewAsync(session, previousView);

        // Act — the scan is held until the key has been handled
        (Task<CancellationToken?> load, string? textAfterKey) = await session.InvokeAsync((app, ctx) =>
        {
            Task<CancellationToken?> started = ctx.Handler.HandleFileSelectedAsync(_jsonObjectFile);
            app.Keyboard.RaiseKeyDownEvent(new Key(key));
            return Task.FromResult((started, GetLoadingText(ctx.ViewManager)));
        });
        scanGate.SetResult();
        await load;
        (Type? viewType, string[] keys) = await ReadTreeAsync(session);

        // Assert
        textAfterKey.Should().Be("Loading…");
        viewType.Should().Be<JsonObjectTreeView>();
        keys.Should().Equal("name", "count");
    }

    [Theory]
    [InlineData("csv", KeyCode.O, typeof(OpenDialog))]
    [InlineData("csv", KeyCode.S, typeof(OpenDialog))]
    [InlineData("csv", (KeyCode)'?', typeof(HelpDialog))]
    [InlineData("jsonl", KeyCode.O, typeof(OpenDialog))]
    [InlineData("jsonl", KeyCode.S, typeof(OpenDialog))]
    [InlineData("jsonl", (KeyCode)'?', typeof(HelpDialog))]
    [InlineData("drilldown", KeyCode.O, typeof(OpenDialog))]
    [InlineData("drilldown", KeyCode.S, typeof(OpenDialog))]
    [InlineData("drilldown", (KeyCode)'?', typeof(HelpDialog))]
    public async Task KeyDown_WhenDialogIsCanceledDuringJsonObjectLoad_ShowsTree(
        string previousView, KeyCode key, Type dialogType)
    {
        // Arrange
        TaskCompletionSource scanGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await StartWithKeyHandlerAsync(scanGate.Task);
        await ShowPreviousViewAsync(session, previousView);
        TaskCompletionSource<Type> dialogShown = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act — the scan is held until the dialog has been canceled
        Task<CancellationToken?> load = await session.InvokeAsync((app, ctx) =>
        {
            Task<CancellationToken?> started = ctx.Handler.HandleFileSelectedAsync(_jsonObjectFile);
            CancelNextDialog(app, app.TopRunnableView, dialogShown);
            app.Keyboard.RaiseKeyDownEvent(new Key(key));
            return Task.FromResult(started);
        });
        Type shownDialog = await dialogShown.Task.WaitAsync(TimeSpan.FromSeconds(30));
        (Type? topType, string? textAfterDialog) = await session.InvokeAsync((app, ctx) =>
            Task.FromResult((app.TopRunnableView?.GetType(), GetLoadingText(ctx.ViewManager))));
        scanGate.SetResult();
        await load;
        (Type? viewType, string[] keys) = await ReadTreeAsync(session);

        // Assert
        shownDialog.Should().Be(dialogType);
        topType.Should().Be<Window>();
        textAfterDialog.Should().Be("Loading…");
        viewType.Should().Be<JsonObjectTreeView>();
        keys.Should().Equal("name", "count");
    }

    [Theory]
    [InlineData("csv")]
    [InlineData("jsonl")]
    [InlineData("drilldown")]
    public async Task KeyDown_WithQKeyWhileJsonObjectIsLoading_RequestsStop(string previousView)
    {
        // Arrange
        TaskCompletionSource scanGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await StartWithKeyHandlerAsync(scanGate.Task);
        await ShowPreviousViewAsync(session, previousView);

        // Act — a new file has no unsaved changes, so no confirmation is shown
        (Task<CancellationToken?> load, bool stopRequested, string? text) = await session.InvokeAsync((app, ctx) =>
        {
            Task<CancellationToken?> started = ctx.Handler.HandleFileSelectedAsync(_jsonObjectFile);
            app.Keyboard.RaiseKeyDownEvent(Key.Q);
            bool? requested = app.TopRunnable?.StopRequested;
            return Task.FromResult((started, requested == true, GetLoadingText(ctx.ViewManager)));
        });
        scanGate.SetResult();
        await load;

        // Assert
        stopRequested.Should().BeTrue();
        text.Should().Be("Loading…");
    }

    [Theory]
    [InlineData("jsonl")]
    [InlineData("csv")]
    public async Task HandleFileSelectedAsync_FromDrillDownTable_ShowsIndexingOverlayOfNewFile(string format)
    {
        // Arrange — the overlay is wired as MainWindow wires it; no completion dismisses it
        using IndexingProgressOverlay overlay = new();
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            viewManager.IndexingProgressVisibilityChanged += overlay.SetVisible;
            FileDialogHandler handler = new(app, state, viewManager, indexer =>
            {
                overlay.Show(window);
                indexer.BuildIndex();
            }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });
        await ShowPreviousViewAsync(session, "drilldown");
        bool[] visibleOnTable = await ReadOverlayVisibilityAsync(session);
        string newFile = FileOfFormat(format);

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(newFile));
        bool[] visibleOnNewFile = await ReadOverlayVisibilityAsync(session);

        // Assert
        visibleOnTable.Should().Equal(false);
        visibleOnNewFile.Should().Equal(true);
    }

    // "csv" opens the CSV file; every other name starts from the JSON Lines file.
    private string FileOfFormat(string format) => format == "csv" ? _csvFile : _jsonLinesFile;

    private static Task<bool[]> ReadOverlayVisibilityAsync(LivePumpTestSession<LiveTestContext<FileDialogHandler>> session) =>
        session.InvokeAsync((app, _) => Task.FromResult<bool[]>(
            [.. (app.TopRunnableView?.SubViews ?? [])
                .OfType<Label>()
                .Where(static l => l.Text.StartsWith(" Indexing…", StringComparison.Ordinal))
                .Select(static l => l.Visible)]));

    /// <summary>Runs the real JSON Object scan only after the gate task completes.</summary>
    private sealed class GatedJsonObjectScanRunner(Task gate) : IJsonObjectScanRunner
    {
        private readonly JsonObjectScanRunner _inner = new();

        public async Task<IReadOnlyList<JsonObjectEntry>> RunAsync(string filePath, CancellationToken ct)
        {
            await gate.WaitAsync(ct);
            return await _inner.RunAsync(filePath, ct);
        }
    }

    // A JSON Object scan started in this session does not begin until scanGate completes.
    private static Task<LivePumpTestSession<LiveTestContext<FileDialogHandler>>> StartWithKeyHandlerAsync(Task scanGate) =>
        LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler recipes = new(app, state, viewManager);
            FileDialogHandler handler = new(app, state, viewManager, static indexer => indexer.BuildIndex(), () => { }, TestSchemaScannerFactories.Csv, _ => { }, recipes, new GatedJsonObjectScanRunner(scanGate));
            new AppKeyHandler(app, state, viewManager, handler, recipes).Subscribe();
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

    // Puts the screen the next file is opened from: a CSV table, a JSON Lines tree or a DrillDown table.
    private async Task ShowPreviousViewAsync(
        LivePumpTestSession<LiveTestContext<FileDialogHandler>> session, string previousView)
    {
        string path = FileOfFormat(previousView);
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(path));
        if (previousView != "drilldown")
        {
            return;
        }

        await session.InvokeAsync((_, ctx) =>
        {
            TableSchema schema = new() { SourceFormat = DataFormat.JsonLines, Columns = [new ColumnSchema { Name = "id", Type = ColumnType.WholeNumber }] };
            DrillDownState drillDown = new(
                [new FocusedTableRow(Encoding.UTF8.GetBytes("{\"id\":1}"), "[0]")],
                schema,
                ViewMode.JsonLinesTree,
                KeyPath: [],
                ActionStack: []);
            ctx.State.EnterFocusedTable(drillDown);
            ctx.ViewManager.SwitchToFocusedTable(drillDown);
            return Task.CompletedTask;
        });
    }

    private static Task<(Type? viewType, string[] keys)> ReadTreeAsync(
        LivePumpTestSession<LiveTestContext<FileDialogHandler>> session) =>
        session.InvokeAsync((_, ctx) => Task.FromResult((
            ctx.ViewManager.GetCurrentView()?.GetType(),
            (ctx.State.JsonObjectEntries ?? []).Select(static e => e.Key).ToArray())));

    // Cancels, with Esc, the first dialog shown over runWindow and reports its type.
    private static void CancelNextDialog(IApplication app, View? runWindow, TaskCompletionSource<Type> shown)
    {
        void OnIteration(object? sender, EventArgs<IApplication?> args)
        {
            if (app.TopRunnableView is not { } topView || ReferenceEquals(topView, runWindow))
            {
                return;
            }

            app.Iteration -= OnIteration;
            shown.TrySetResult(topView.GetType());
            app.Keyboard.RaiseKeyDownEvent(Key.Esc);
        }

        app.Iteration += OnIteration;
    }

    private static string? GetLoadingText(ViewManager viewManager) =>
        viewManager.GetCurrentView() is LoadingView loadingView
            ? loadingView.SubViews.OfType<Label>().Single().Text
            : null;

    [Fact]
    public async Task HandleFileSelectedAsync_JsonObjectFile_SwitchesToJsonObjectTree()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonObjectFile));
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.JsonObjectTree);
        viewType.Should().Be<JsonObjectTreeView>();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_SupportedFile_ReturnsTokenOfStartedSession()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        CancellationToken? returnedToken = await session.InvokeAsync(
            (_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonObjectFile));
        CancellationToken currentToken = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.State.Cts.Token));

        // Assert
        returnedToken.Should().Be(currentToken);
        returnedToken.HasValue.Should().BeTrue();
        returnedToken.GetValueOrDefault().IsCancellationRequested.Should().BeFalse();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_UnsupportedFile_ReturnsNoToken()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        CancellationToken? returnedToken = await session.InvokeAsync(
            (_, ctx) => ctx.Handler.HandleFileSelectedAsync(_unsupportedFile));

        // Assert
        returnedToken.Should().BeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonObjectFile_WhenCancelled_DoesNotSwitchView()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            viewManager.SwitchToFileSelection();

            // _stopIndexing is called after RenewCtsWithCancel(), so cancelling state.Cts
            // here pre-cancels the token before TopLevelScanner.Scan runs.
            FileDialogHandler handler = new(app, state, viewManager, _ => { },
                () => state.Cts.Cancel(), TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonObjectFile));
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().NotBe(ViewMode.JsonObjectTree);
        viewType.Should().NotBe<JsonObjectTreeView>();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonLinesFileBeforeFirstCheckpoint_DoesNotSwitchToTreeView()
    {
        // Arrange
        TaskCompletionSource tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            viewManager.SwitchToFileSelection(); // Ensure initial view is not null

            FileDialogHandler handler = new(app, state, viewManager, _ =>
            {
                // Do NOT start indexing yet, so FirstCheckpointReached won't fire
                tcs.TrySetResult();
            }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act — the pump stays live for the whole scenario: start the handler, wait for
        // _onIndexerStart's completion, then read the pre-checkpoint state on the loop thread.
        Task handleTask = await session.InvokeAsync(async (_, ctx) =>
        {
            Task task = ctx.Handler.HandleFileSelectedAsync(_jsonLinesFile);
            await tcs.Task; // Wait until _onIndexerStart is called
            return task;
        });
        (ViewMode modeBeforeCheckpoint, Type? viewTypeBeforeCheckpoint) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        handleTask.IsCompleted.Should().BeFalse();
        modeBeforeCheckpoint.Should().NotBe(ViewMode.JsonLinesTree);
        viewTypeBeforeCheckpoint.Should().NotBe<JsonLinesTreeView>();

        // Cleanup: actually start indexing to let the task complete, on the same live pump.
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.State.RowIndexer.Should().NotBeNull();
            ctx.State.RowIndexer.BuildIndex();
            return handleTask;
        });
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonLinesFile_NotifiesFilePathChangedWithSelectedPath()
    {
        // Arrange
        List<string> notifiedPaths = [];
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(
                app,
                state,
                viewManager,
                indexer => Task.Run(() => indexer.BuildIndex()),
                () => { },
                TestSchemaScannerFactories.JsonLines,
                notifiedPaths.Add, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonLinesFile));
        string[] paths = await session.InvokeAsync((_, _) => Task.FromResult(notifiedPaths.ToArray()));

        // Assert
        paths.Should().Equal(_jsonLinesFile);
    }

    [Fact]
    public async Task HandleFileSelectedAsync_UnsupportedFile_DoesNotNotifyFilePathChanged()
    {
        // Arrange
        List<string> notifiedPaths = [];
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(
                app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.JsonLines, notifiedPaths.Add, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_unsupportedFile));
        string[] paths = await session.InvokeAsync((_, _) => Task.FromResult(notifiedPaths.ToArray()));

        // Assert
        paths.Should().BeEmpty();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_WhenDrillDownStateIsPopulated_ResetsDrillDownState()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));

            TableSchema schema = new()
            {
                SourceFormat = DataFormat.JsonObject,
                Columns = [new ColumnSchema { Name = "col1", Type = ColumnType.Text }]
            };
            DrillDownState drillDown = new(
                [new FocusedTableRow(JsonRawBytes.Empty, "[0]")],
                schema,
                ViewMode.JsonObjectTree,
                KeyPath: [],
                ActionStack: []);
            state.EnterFocusedTable(drillDown);

            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonObjectFile));
        DrillDownState? drillDown = await session.InvokeAsync((_, ctx) => Task.FromResult(ctx.State.GetDrillDownOrNull()));

        // Assert
        drillDown.Should().BeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_WhenSessionWasDirty_StartsNewSessionClean()
    {
        // Arrange — opening a new file discards the previous session's stack; the fresh session
        // must not inherit its unsaved-changes flag
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.AddMorphAction(new RenameColumnAction { OldName = "col1", NewName = "new_col1" });
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonObjectFile));
        (bool hasUnsavedChanges, int actionStack) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.HasUnsavedChanges, ctx.State.ActionStack.Count)));

        // Assert
        hasUnsavedChanges.Should().BeFalse();
        actionStack.Should().Be(0);
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonObjectFile_PopulatesJsonObjectEntries()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonObjectFile));
        string[]? entryKeys = await session.InvokeAsync((_, ctx) =>
            Task.FromResult(ctx.State.JsonObjectEntries?.Select(e => e.Key).ToArray()));

        // Assert
        entryKeys.Should().Equal("name", "count");
    }

    [Fact]
    public async Task HandleFileSelectedAsync_NonJsonObjectFile_ResetsJsonObjectEntriesToNull()
    {
        // Arrange
        IRowIndexer? capturedIndexer = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.EnterJsonObjectTree([new JsonObjectEntry("stale", JsonRawBytes.Empty)]);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer =>
            {
                capturedIndexer = indexer;
                Task.Run(() => indexer.BuildIndex());
            }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonLinesFile));
        IReadOnlyList<JsonObjectEntry>? entries = await session.InvokeAsync((_, ctx) => Task.FromResult(ctx.State.JsonObjectEntries));

        // Assert
        entries.Should().BeNull();
        capturedIndexer.Should().NotBeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_CsvFile_SwitchesToCsvTable()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_csvFile));
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.CsvTable);
        viewType.Should().Be<CsvTableView>();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_CsvFile_StartsBackgroundScanOnlyAfterIndexingCompletes()
    {
        // Arrange
        GatedSchemaScanner scanner = new(CreateCsvTextColumnSchema());
        scanner.Release();
        TaskCompletionSource<IRowIndexer> indexerStarted = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(
                app, state, viewManager, indexer => indexerStarted.TrySetResult(indexer), () => { }, _ => scanner, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_csvFile));
        IRowIndexer indexer = await indexerStarted.Task.WaitAsync(TimeSpan.FromSeconds(30));
        bool startedBeforeIndexing = scanner.BackgroundScanStarted.IsCompleted;
        indexer.BuildIndex();
        await scanner.BackgroundScanStarted.WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        startedBeforeIndexing.Should().BeFalse();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_CsvSessionReplacedDuringInitialScan_KeepsReplacementFileState()
    {
        // Arrange
        using TempFile tempFile = TempFile.ReservePath(".csv");
        string csvPath = tempFile.Path;
        await File.WriteAllTextAsync(csvPath, "col1\ndata1");
        GatedSchemaScanner scanner = new(CreateCsvTextColumnSchema());
        TableSchema? callbackSchema = null;
        int indexerStartCount = 0;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.SetSchemaRefinedCallback(schema => callbackSchema = schema);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(
                app, state, viewManager, _ => Interlocked.Increment(ref indexerStartCount), () => { }, _ => scanner, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });
        TableSchema replacementSchema = new()
        {
            Columns = [new ColumnSchema { Name = "id", Type = ColumnType.WholeNumber }],
            SourceFormat = DataFormat.Csv
        };

        // Act — start the load on the UI loop without awaiting it, then replace the
        // session on the UI loop while the gated initial scan is still pending.
        Task loadTask = Task.CompletedTask;
        await session.InvokeAsync((_, ctx) =>
        {
            loadTask = ctx.Handler.HandleFileSelectedAsync(csvPath);
            return Task.CompletedTask;
        });
        await scanner.Started.WaitAsync(TimeSpan.FromSeconds(30));
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.State.RenewCtsWithCancel();
            ctx.State.ApplyRefinedSchema(replacementSchema);
            return Task.CompletedTask;
        });
        scanner.Release();
        await loadTask;
        (ViewMode mode, Type? viewType, TableSchema? schema) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType(), ctx.State.Schema)));

        // Assert
        mode.Should().Be(ViewMode.FileSelection);
        viewType.Should().BeNull();
        schema.Should().BeSameAs(replacementSchema);
        callbackSchema.Should().BeNull();
        Volatile.Read(ref indexerStartCount).Should().Be(0);
    }

    [Fact]
    public async Task HandleFileSelectedAsync_SessionReplacedDuringInitialScan_ReturnsCanceledToken()
    {
        // Arrange
        using TempFile tempFile = TempFile.ReservePath(".csv");
        await File.WriteAllTextAsync(tempFile.Path, "col1\ndata1");
        GatedSchemaScanner scanner = new(CreateCsvTextColumnSchema());
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(
                app, state, viewManager, _ => { }, () => { }, _ => scanner, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        Task<CancellationToken?> loadTask = Task.FromResult<CancellationToken?>(null);
        await session.InvokeAsync((_, ctx) =>
        {
            loadTask = ctx.Handler.HandleFileSelectedAsync(tempFile.Path);
            return Task.CompletedTask;
        });
        // Released even when a step above the release fails, so no scan is left pending.
        try
        {
            await scanner.Started.WaitAsync(TimeSpan.FromSeconds(30));
            await session.InvokeAsync((_, ctx) =>
            {
                ctx.State.RenewCtsWithCancel();
                return Task.CompletedTask;
            });
        }
        finally
        {
            scanner.Release();
        }

        CancellationToken? returnedToken = await loadTask.WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        returnedToken.HasValue.Should().BeTrue();
        returnedToken.GetValueOrDefault().IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_CsvScanFailsAfterSessionReplacement_ShowsNoStaleError()
    {
        // Arrange
        using TempFile tempFile = TempFile.ReservePath(".csv");
        string csvPath = tempFile.Path;
        await File.WriteAllTextAsync(csvPath, "col1\ndata1");
        GatedSchemaScanner scanner = new(CreateCsvTextColumnSchema(), new InvalidOperationException("scan failed"));
        TableSchema? callbackSchema = null;
        int indexerStartCount = 0;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.SetSchemaRefinedCallback(schema => callbackSchema = schema);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(
                app, state, viewManager, _ => Interlocked.Increment(ref indexerStartCount), () => { }, _ => scanner, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });
        TableSchema replacementSchema = new()
        {
            Columns = [new ColumnSchema { Name = "id", Type = ColumnType.WholeNumber }],
            SourceFormat = DataFormat.Csv
        };

        // Act — start the load on the UI loop, replace the session on the
        // UI loop, then release the configured failing scan.
        Task loadTask = Task.CompletedTask;
        await session.InvokeAsync((_, ctx) =>
        {
            loadTask = ctx.Handler.HandleFileSelectedAsync(csvPath);
            return Task.CompletedTask;
        });
        await scanner.Started.WaitAsync(TimeSpan.FromSeconds(30));
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.State.RenewCtsWithCancel();
            ctx.State.ApplyRefinedSchema(replacementSchema);
            return Task.CompletedTask;
        });
        scanner.Release();
        await loadTask;
        (ViewMode mode, Type? viewType, TableSchema? schema) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType(), ctx.State.Schema)));

        // Assert — no stale error view is shown for the replaced session.
        mode.Should().Be(ViewMode.FileSelection);
        viewType.Should().BeNull();
        schema.Should().BeSameAs(replacementSchema);
        callbackSchema.Should().BeNull();
        Volatile.Read(ref indexerStartCount).Should().Be(0);
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonObjectSessionReplacedAfterResultIsPosted_KeepsReplacementFileState()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) =>
        {
            LoadThenReplaceSession(ctx.Handler, ctx.State, _jsonObjectFile);
            return Task.CompletedTask;
        });
        (ViewMode mode, Type? viewType, object? entries) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType(), ctx.State.JsonObjectEntries)));

        // Assert
        mode.Should().Be(ViewMode.FileSelection);
        // Nothing replaced the loading view: a real new load would, the stale result must not
        viewType.Should().Be<LoadingView>();
        entries.Should().BeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonLinesSessionReplacedAfterResultIsPosted_KeepsReplacementFileState()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer => indexer.BuildIndex(), () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) =>
        {
            LoadThenReplaceSession(ctx.Handler, ctx.State, _jsonLinesFile);
            return Task.CompletedTask;
        });
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.FileSelection);
        viewType.Should().BeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonArraySessionReplacedAfterResultIsPosted_KeepsReplacementFileState()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer => indexer.BuildIndex(), () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) =>
        {
            LoadThenReplaceSession(ctx.Handler, ctx.State, _jsonArrayFile);
            return Task.CompletedTask;
        });
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.FileSelection);
        viewType.Should().BeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonObjectSessionReplacedAfterErrorIsPosted_ShowsNoStaleError()
    {
        // Arrange
        using TempFile malformedJsonFile = TempFile.ReservePath(".json");
        await File.WriteAllTextAsync(malformedJsonFile.Path, "{\"a\":");
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) =>
        {
            LoadThenReplaceSession(ctx.Handler, ctx.State, malformedJsonFile.Path);
            return Task.CompletedTask;
        });
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.FileSelection);
        // Nothing replaced the loading view: a real new load would, the stale result must not
        viewType.Should().Be<LoadingView>();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonLinesSessionReplacedAfterErrorIsPosted_ShowsNoStaleError()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => throw new InvalidOperationException("load failed"), () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) =>
        {
            LoadThenReplaceSession(ctx.Handler, ctx.State, _jsonLinesFile);
            return Task.CompletedTask;
        });
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.FileSelection);
        viewType.Should().BeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonArraySessionReplacedAfterErrorIsPosted_ShowsNoStaleError()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => throw new InvalidOperationException("load failed"), () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) =>
        {
            LoadThenReplaceSession(ctx.Handler, ctx.State, _jsonArrayFile);
            return Task.CompletedTask;
        });
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.FileSelection);
        viewType.Should().BeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonLinesSessionReplacedBeforeFirstCheckpoint_KeepsReplacementFileState()
    {
        // Arrange
        IRowIndexer? capturedIndexer = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer => capturedIndexer = indexer, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        Task loadTask = await session.InvokeAsync((_, ctx) => Task.FromResult(ctx.Handler.HandleFileSelectedAsync(_jsonLinesFile)));
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.State.RenewCtsWithCancel();
            return Task.CompletedTask;
        });
        IRowIndexer indexer = capturedIndexer ?? throw new InvalidOperationException("The indexer was not captured.");
        indexer.BuildIndex();
        await loadTask;
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.FileSelection);
        viewType.Should().BeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonArraySessionReplacedBeforeFirstCheckpoint_KeepsReplacementFileState()
    {
        // Arrange
        IRowIndexer? capturedIndexer = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer => capturedIndexer = indexer, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        Task loadTask = await session.InvokeAsync((_, ctx) => Task.FromResult(ctx.Handler.HandleFileSelectedAsync(_jsonArrayFile)));
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.State.RenewCtsWithCancel();
            return Task.CompletedTask;
        });
        IRowIndexer indexer = capturedIndexer ?? throw new InvalidOperationException("The indexer was not captured.");
        indexer.BuildIndex();
        await loadTask;
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.FileSelection);
        viewType.Should().BeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonLinesLoadFailsAfterSessionReplacement_ShowsNoStaleError()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager,
                _ =>
                {
                    state.RenewCtsWithCancel();
                    throw new InvalidOperationException("load failed");
                },
                () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonLinesFile));
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.FileSelection);
        viewType.Should().BeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonArrayLoadFailsAfterSessionReplacement_ShowsNoStaleError()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager,
                _ =>
                {
                    state.RenewCtsWithCancel();
                    throw new InvalidOperationException("load failed");
                },
                () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonArrayFile));
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.FileSelection);
        viewType.Should().BeNull();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonObjectScanFails_ShowsError()
    {
        // Arrange
        using TempFile malformedJsonFile = TempFile.ReservePath(".json");
        await File.WriteAllTextAsync(malformedJsonFile.Path, "{\"a\":");
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(malformedJsonFile.Path));
        (ViewMode mode, Type? viewType, string? errorText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((ctx.State.CurrentMode, view?.GetType(), text));
        });

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        viewType.Should().Be<PlaceholderView>();
        errorText.Should().StartWith("Error loading JSON Object:");
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonLinesLoadFails_ShowsError()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => throw new InvalidOperationException("load failed"), () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonLinesFile));
        (ViewMode mode, Type? viewType, string? errorText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((ctx.State.CurrentMode, view?.GetType(), text));
        });

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        viewType.Should().Be<PlaceholderView>();
        errorText.Should().Be("Error loading JSON Lines: load failed");
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonArrayLoadFails_ShowsError()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => throw new InvalidOperationException("load failed"), () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonArrayFile));
        (ViewMode mode, Type? viewType, string? errorText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((ctx.State.CurrentMode, view?.GetType(), text));
        });

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        viewType.Should().Be<PlaceholderView>();
        errorText.Should().Be("Error loading JSON Array: load failed");
    }

    private static void LoadThenReplaceSession(FileDialogHandler handler, AppState state, string path)
    {
        Task.Run(() => handler.HandleFileSelectedAsync(path)).GetAwaiter().GetResult();
        state.RenewCtsWithCancel();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonArrayFile_SwitchesToTreeViewAfterFirstCheckpoint()
    {
        // Arrange
        IRowIndexer? capturedIndexer = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer =>
            {
                capturedIndexer = indexer;
                // Simulate indexing start
                Task.Run(() => indexer.BuildIndex());
            }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonArrayFile));
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.JsonArrayTree);
        viewType.Should().Be<JsonArrayTreeView>();
        capturedIndexer.Should().NotBeNull();
        capturedIndexer.TotalRows.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonLinesIndexingFails_DoesNotSwitchToTreeView()
    {
        // Arrange
        IRowIndexer? capturedIndexer = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer =>
            {
                capturedIndexer = indexer;
                File.Delete(_jsonLinesFile);
                Task.Run(() => indexer.BuildIndex());
            }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        ViewMode modeBefore = await session.InvokeAsync((_, ctx) => Task.FromResult(ctx.State.CurrentMode));
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonLinesFile));
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        capturedIndexer.Should().NotBeNull();
        IRowIndexer indexer = capturedIndexer ?? throw new InvalidOperationException("The indexer was not captured.");
        IndexingFailed failed = indexer.IndexingStatus.Should().BeOfType<IndexingFailed>().Which;
        failed.Reason.Should().BeOfType<FileNotFoundException>();
        mode.Should().Be(modeBefore);
        viewType.Should().NotBe<JsonLinesTreeView>();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonArrayIndexingFails_DoesNotSwitchToTreeView()
    {
        // Arrange
        IRowIndexer? capturedIndexer = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer =>
            {
                capturedIndexer = indexer;
                File.Delete(_jsonArrayFile);
                Task.Run(() => indexer.BuildIndex());
            }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        ViewMode modeBefore = await session.InvokeAsync((_, ctx) => Task.FromResult(ctx.State.CurrentMode));
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonArrayFile));
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        capturedIndexer.Should().NotBeNull();
        IRowIndexer indexer = capturedIndexer ?? throw new InvalidOperationException("The indexer was not captured.");
        IndexingFailed failed = indexer.IndexingStatus.Should().BeOfType<IndexingFailed>().Which;
        failed.Reason.Should().BeOfType<FileNotFoundException>();
        mode.Should().Be(modeBefore);
        viewType.Should().NotBe<JsonArrayTreeView>();
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonLinesIndexingFailsAfterErrorShown_KeepsErrorScreen()
    {
        // Arrange — ShowError is invoked synchronously inside onIndexerStart (standing in for
        // MainWindow's completion handler), so the later switch callback must keep the error screen.
        IRowIndexer? capturedIndexer = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer =>
            {
                capturedIndexer = indexer;
                File.Delete(_jsonLinesFile);
                Exception? thrown = Record.Exception(() => indexer.BuildIndex());
                viewManager.ShowError($"Error building row index: {((IndexingFailed)indexer.IndexingStatus).Reason.Message}");
            }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonLinesFile));
        (ViewMode mode, bool isPlaceholder, string? errorText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((ctx.State.CurrentMode, view is PlaceholderView, text));
        });

        // Assert
        capturedIndexer.Should().NotBeNull();
        IRowIndexer indexer = capturedIndexer ?? throw new InvalidOperationException("The indexer was not captured.");
        IndexingFailed failed = indexer.IndexingStatus.Should().BeOfType<IndexingFailed>().Which;
        failed.Reason.Should().BeOfType<FileNotFoundException>();
        mode.Should().Be(ViewMode.PlaceholderView);
        isPlaceholder.Should().BeTrue();
        errorText.Should().Be($"Error building row index: {((IndexingFailed)indexer.IndexingStatus).Reason.Message}");
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonArrayIndexingFailsAfterErrorShown_KeepsErrorScreen()
    {
        // Arrange — ShowError is invoked synchronously inside onIndexerStart (standing in for
        // MainWindow's completion handler), so the later switch callback must keep the error screen.
        IRowIndexer? capturedIndexer = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer =>
            {
                capturedIndexer = indexer;
                File.Delete(_jsonArrayFile);
                Exception? thrown = Record.Exception(() => indexer.BuildIndex());
                viewManager.ShowError($"Error building row index: {((IndexingFailed)indexer.IndexingStatus).Reason.Message}");
            }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_jsonArrayFile));
        (ViewMode mode, bool isPlaceholder, string? errorText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((ctx.State.CurrentMode, view is PlaceholderView, text));
        });

        // Assert
        capturedIndexer.Should().NotBeNull();
        IRowIndexer indexer = capturedIndexer ?? throw new InvalidOperationException("The indexer was not captured.");
        IndexingFailed failed = indexer.IndexingStatus.Should().BeOfType<IndexingFailed>().Which;
        failed.Reason.Should().BeOfType<FileNotFoundException>();
        mode.Should().Be(ViewMode.PlaceholderView);
        isPlaceholder.Should().BeTrue();
        errorText.Should().Be($"Error building row index: {((IndexingFailed)indexer.IndexingStatus).Reason.Message}");
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonArrayIndexingFailsAfterFirstCheckpoint_KeepsErrorScreen()
    {
        // Arrange — a malformed token after 1500 valid elements: the first checkpoint fires
        // before the failure, so the switch callback runs after ShowError.
        string jsonArrayFile = _tempFiles.Create(".json", "[" + string.Concat(Enumerable.Repeat("{\"id\":1},", 1500)) + "}");
        IRowIndexer? capturedIndexer = null;
        IndexingStatus? statusAtFirstCheckpoint = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer =>
            {
                capturedIndexer = indexer;
                indexer.FirstCheckpointReached += () => statusAtFirstCheckpoint = indexer.IndexingStatus;
                Exception? thrown = Record.Exception(() => indexer.BuildIndex());
                viewManager.ShowError($"Error building row index: {((IndexingFailed)indexer.IndexingStatus).Reason.Message}");
            }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(jsonArrayFile));
        (ViewMode mode, bool isPlaceholder, string? errorText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((ctx.State.CurrentMode, view is PlaceholderView, text));
        });

        // Assert
        capturedIndexer.Should().NotBeNull();
        IRowIndexer indexer = capturedIndexer ?? throw new InvalidOperationException("The indexer was not captured.");
        IndexingFailed failed = indexer.IndexingStatus.Should().BeOfType<IndexingFailed>().Which;
        failed.Reason.Should().BeAssignableTo<JsonException>();
        statusAtFirstCheckpoint.Should().BeOfType<IndexingRunning>();
        mode.Should().Be(ViewMode.PlaceholderView);
        isPlaceholder.Should().BeTrue();
        errorText.Should().Be($"Error building row index: {((IndexingFailed)indexer.IndexingStatus).Reason.Message}");
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonLinesIndexingFailsAfterSwitchPosted_KeepsErrorScreen()
    {
        // Arrange — 1500 rows make the first checkpoint fire before the end of the scan
        string jsonLinesFile = _tempFiles.Create(".jsonl", string.Concat(Enumerable.Repeat("{\"id\":1}\n", 1500)));
        IRowIndexer? capturedIndexer = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer => capturedIndexer = indexer, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });
        bool switchPosted = false;
        IndexingStatus? statusWhenPosted = null;

        // Act — the UI thread stays busy in this callback, so the switch is posted but cannot run yet
        await session.InvokeAsync((_, ctx) =>
        {
            Task selection = ctx.Handler.HandleFileSelectedAsync(jsonLinesFile);
            capturedIndexer.Should().NotBeNull();
            IRowIndexer indexer = capturedIndexer ?? throw new InvalidOperationException("The indexer was not captured.");
            // Subscribed after the handler's own wait, so this runs once the switch is already posted
            indexer.FirstCheckpointReached += () =>
            {
                switchPosted = selection.Wait(TimeSpan.FromSeconds(10));
                statusWhenPosted = indexer.IndexingStatus;
                throw new IOException("boom");
            };
            Record.Exception(() => indexer.BuildIndex());
            ctx.ViewManager.ShowError($"Error building row index: {((IndexingFailed)indexer.IndexingStatus).Reason.Message}");
            return Task.CompletedTask;
        });
        (ViewMode mode, Type? viewType, string? errorText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((ctx.State.CurrentMode, view?.GetType(), text));
        });

        // Assert
        switchPosted.Should().BeTrue();
        statusWhenPosted.Should().BeOfType<IndexingRunning>();
        mode.Should().Be(ViewMode.PlaceholderView);
        viewType.Should().Be<PlaceholderView>();
        errorText.Should().Be("Error building row index: boom");
    }

    [Fact]
    public async Task HandleFileSelectedAsync_JsonArrayIndexingFailsAfterSwitchPosted_KeepsErrorScreen()
    {
        // Arrange — 1500 elements make the first checkpoint fire before the end of the scan
        string jsonArrayFile = _tempFiles.Create(".json", $"[{string.Join(",", Enumerable.Range(0, 1500).Select(_ => "{\"id\":1}"))}]");
        IRowIndexer? capturedIndexer = null;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer => capturedIndexer = indexer, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });
        bool switchPosted = false;
        IndexingStatus? statusWhenPosted = null;

        // Act — the UI thread stays busy in this callback, so the switch is posted but cannot run yet
        await session.InvokeAsync((_, ctx) =>
        {
            Task selection = ctx.Handler.HandleFileSelectedAsync(jsonArrayFile);
            capturedIndexer.Should().NotBeNull();
            IRowIndexer indexer = capturedIndexer ?? throw new InvalidOperationException("The indexer was not captured.");
            // Subscribed after the handler's own wait, so this runs once the switch is already posted
            indexer.FirstCheckpointReached += () =>
            {
                switchPosted = selection.Wait(TimeSpan.FromSeconds(10));
                statusWhenPosted = indexer.IndexingStatus;
                throw new IOException("boom");
            };
            Record.Exception(() => indexer.BuildIndex());
            ctx.ViewManager.ShowError($"Error building row index: {((IndexingFailed)indexer.IndexingStatus).Reason.Message}");
            return Task.CompletedTask;
        });
        (ViewMode mode, Type? viewType, string? errorText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((ctx.State.CurrentMode, view?.GetType(), text));
        });

        // Assert
        switchPosted.Should().BeTrue();
        statusWhenPosted.Should().BeOfType<IndexingRunning>();
        mode.Should().Be(ViewMode.PlaceholderView);
        viewType.Should().Be<PlaceholderView>();
        errorText.Should().Be("Error building row index: boom");
    }

    [Fact]
    public async Task HandleFileSelectedAsync_UnsupportedExtension_ShowsErrorAndSwitchesToPlaceholderView()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.HandleFileSelectedAsync(_unsupportedFile));
        (ViewMode mode, bool isPlaceholder, string? placeholderText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((ctx.State.CurrentMode, view is PlaceholderView, text));
        });

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        isPlaceholder.Should().BeTrue();
        placeholderText.Should().Contain("Unsupported file format: .txt");
    }

    [Fact]
    public async Task ShowAsync_WithAcceptedOpenDialog_SwitchesToJsonLinesTreeView()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer =>
            {
                Task.Run(() => indexer.BuildIndex());
            }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act — drive the real OpenDialog to acceptance, exercising the ShowAsync continuation
        // that reads dialog.Canceled/dialog.Path (and calls into HandleFileSelectedAsync) after
        // IApplication.RunAsync returns.
        await session.InvokeAsync((app, ctx) =>
        {
            AcceptFirstOpenDialog(app, _jsonLinesFile);
            return ctx.Handler.ShowAsync();
        });
        (ViewMode mode, Type? viewType) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, ctx.ViewManager.GetCurrentView()?.GetType())));

        // Assert
        mode.Should().Be(ViewMode.JsonLinesTree);
        viewType.Should().Be<JsonLinesTreeView>();
    }

    [Fact]
    public async Task ShowAsync_WithRecipeSelectedInOpenDialog_LoadsRecipeIntoCurrentFile()
    {
        // Arrange
        string recipePath = _tempFiles.ReservePath(".yaml");
        RenameColumnAction action = new() { OldName = "old", NewName = "new" };
        Result saveResult = await new RecipeManager().SaveAsync(new Recipe { Name = "test", Actions = [action] }, recipePath);
        saveResult.IsSuccess.Should().BeTrue();

        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_jsonLinesFile);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((app, ctx) =>
        {
            AcceptFirstOpenDialog(app, recipePath, (int)OpenTarget.Recipe);
            return ctx.Handler.ShowAsync();
        });
        (IMorphAction[] actionStack, string currentFilePath) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.ActionStack.ToArray(), ctx.State.CurrentFilePath)));

        // Assert
        actionStack.Should().Equal(action);
        currentFilePath.Should().Be(_jsonLinesFile);
    }

    [Fact]
    public async Task ShowAsync_WithNoFileOpen_ShowsNoTargetSelector()
    {
        // Arrange
        bool hasSelector = true;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer => Task.Run(() => indexer.BuildIndex()), () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((app, ctx) =>
        {
            InspectFirstOpenDialog(app, dialog =>
            {
                hasSelector = dialog.SubViews.OfType<OptionSelector>().Any();
                dialog.Path = _jsonLinesFile;
                dialog.InvokeCommand(Command.Accept);
            });
            return ctx.Handler.ShowAsync();
        });

        // Assert
        hasSelector.Should().BeFalse();
    }

    [Fact]
    public async Task ShowAsync_WithFileOpenAndDataSelected_OpensChosenPathAsDataFile()
    {
        // Arrange
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_csvFile);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer => Task.Run(() => indexer.BuildIndex()), () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((app, ctx) =>
        {
            AcceptFirstOpenDialog(app, _jsonLinesFile, (int)OpenTarget.DataFile);
            return ctx.Handler.ShowAsync();
        });
        string currentFilePath = await session.InvokeAsync((_, ctx) => Task.FromResult(ctx.State.CurrentFilePath));

        // Assert
        currentFilePath.Should().Be(_jsonLinesFile);
    }

    [Fact]
    public async Task ShowAsync_WithFileOpen_PlacesTargetSelectorBelowFileList()
    {
        // Arrange
        bool selectorBelowList = false;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_csvFile);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, indexer => Task.Run(() => indexer.BuildIndex()), () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((app, ctx) =>
        {
            InspectFirstOpenDialog(app, dialog =>
            {
                dialog.Layout();
                View list = dialog.SubViews.Single(v => v.Id == "_tableViewContainer");
                View selector = dialog.SubViews.OfType<OptionSelector>().Single();
                selectorBelowList = selector.Frame.Y >= list.Frame.Y + list.Frame.Height;
                app.RequestStop();
            });
            return ctx.Handler.ShowAsync();
        });

        // Assert
        selectorBelowList.Should().BeTrue();
    }

    private sealed record ListingCheck(string Screen, string[] Absent);

    private Task<LivePumpTestSession<LiveTestContext<FileDialogHandler>>> StartSessionWithCsvOpenAsync() =>
        LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_csvFile);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            FileDialogHandler handler = new(app, state, viewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { }, new RecipeCommandHandler(app, state, viewManager), new JsonObjectScanRunner());
            return new LiveTestContext<FileDialogHandler>(state, viewManager, handler);
        });

    private static readonly TimeSpan StepDeadline = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StepPollInterval = TimeSpan.FromMilliseconds(10);

    // Runs ShowAsync and drives the dialog one step per loop iteration. A step returns true once
    // its work is done and false to be tried again on the next iteration (waiting for something
    // observable). A step that is not done within StepDeadline of the monotonic clock fails the test.
    // The handler detaches itself after the last step and on failure, and always when ShowAsync
    // ends (also by exception or cancellation); the next poll is queued only while steps remain.
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A step failure on the UI loop would crash the test host; it is captured and rethrown to the test.")]
    [SuppressMessage("Maintainability", "CA1508:Avoid dead conditional code", Justification = "The analyzer does not see the assignment inside the event handler.")]
    private static async Task RunOpenDialogStepsAsync(
        IApplication app, FileDialogHandler handler, params Func<OpenDialog, bool>[] steps)
    {
        int next = 0;
        Stopwatch stepTimer = Stopwatch.StartNew();
        ExceptionDispatchInfo? failure = null;
        EventHandler<EventArgs<IApplication?>>? onIteration = null;
        onIteration = (_, _) =>
        {
            try
            {
                if (app.TopRunnableView is OpenDialog dialog && steps[next](dialog))
                {
                    next++;
                    stepTimer.Restart();
                }
                else if (stepTimer.Elapsed > StepDeadline)
                {
                    throw new TimeoutException($"Step {next} did not complete within {StepDeadline}.");
                }
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
                app.RequestStop();
                next = steps.Length;
            }

            if (next < steps.Length)
            {
                app.AddTimeout(StepPollInterval, () => false);
                return;
            }

            app.Iteration -= onIteration;
        };
        app.Iteration += onIteration;

        try
        {
            await handler.ShowAsync().ConfigureAwait(true);
        }
        finally
        {
            app.Iteration -= onIteration;
        }

        failure?.Throw();
    }

    private static Func<OpenDialog, bool> SetPath(string path) => dialog =>
    {
        dialog.Path = path;
        return true;
    };

    private static Func<OpenDialog, bool> SelectTarget(OpenTarget target) => dialog =>
    {
        dialog.SubViews.OfType<OptionSelector>().Single().Value = (int)target;
        return true;
    };

    private static Func<OpenDialog, bool> PressBack() => dialog =>
    {
        dialog.SubViews.OfType<Button>().Single(b => b.Text == Glyphs.LeftArrow + "-").InvokeCommand(Command.Accept);
        return true;
    };

    // Waits (by retrying) until every expected name is on screen, then records the screen.
    private static Func<OpenDialog, bool> CaptureListing(
        IApplication app, List<ListingCheck> checks, string[] present, string[] absent) => _ =>
    {
        app.LayoutAndDraw();
        string screen = ScreenText(app);
        bool listed = present.All(name => screen.Contains(name, StringComparison.Ordinal));
        if (listed)
        {
            checks.Add(new ListingCheck(screen, absent));
        }

        return listed;
    };

    private static Func<OpenDialog, bool> Finish(IApplication app) => _ =>
    {
        app.RequestStop();
        return true;
    };

    // Short names: the dialog's Filename column is narrow, so long names are cut on screen.
    private static DirectoryInfo CreateListingDirectories()
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory();
        try
        {
            DirectoryInfo sub = root.CreateSubdirectory("sub");
            File.WriteAllText(Path.Combine(root.FullName, "c.csv"), "a\n1\n");
            File.WriteAllText(Path.Combine(root.FullName, "d.yaml"), "name: x\n");
            File.WriteAllText(Path.Combine(sub.FullName, "a.csv"), "a\n1\n");
            File.WriteAllText(Path.Combine(sub.FullName, "b.json"), "[]");
            File.WriteAllText(Path.Combine(sub.FullName, "e.jsonl"), "{}\n");
            File.WriteAllText(Path.Combine(sub.FullName, "f.yaml"), "name: x\n");
            return root;
        }
        catch
        {
            root.Delete(true);
            throw;
        }
    }

    [Fact]
    public async Task ShowAsync_SwitchingDataToRecipeAndBack_ListsOnlyFilesOfSelectedTarget()
    {
        // Arrange
        DirectoryInfo root = CreateListingDirectories();
        try
        {
            string subPath = Path.Combine(root.FullName, "sub");
            List<ListingCheck> checks = [];
            await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await StartSessionWithCsvOpenAsync();

            // Act
            await session.InvokeAsync((app, ctx) => RunOpenDialogStepsAsync(
                app,
                ctx.Handler,
                SetPath(subPath),
                CaptureListing(app, checks, ["a.csv", "b.json", "e.jsonl"], ["f.yaml"]),
                SelectTarget(OpenTarget.Recipe),
                CaptureListing(app, checks, ["f.yaml"], ["a.csv", "b.json", "e.jsonl"]),
                SelectTarget(OpenTarget.DataFile),
                CaptureListing(app, checks, ["a.csv", "b.json", "e.jsonl"], ["f.yaml"]),
                Finish(app)));

            // Assert
            checks.Should().HaveCount(3).And.OnlyContain(check => check.Absent.All(name => !check.Screen.Contains(name, StringComparison.Ordinal)));
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task ShowAsync_AfterSwitchingToRecipe_ListsRecipeFilesWhenGoingBackThroughHistory()
    {
        // Arrange
        DirectoryInfo root = CreateListingDirectories();
        try
        {
            string subPath = Path.Combine(root.FullName, "sub");
            List<ListingCheck> checks = [];
            await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await StartSessionWithCsvOpenAsync();

            // Act — the switch moves to the parent and back, so Back visits the parent, then sub
            await session.InvokeAsync((app, ctx) => RunOpenDialogStepsAsync(
                app,
                ctx.Handler,
                SetPath(subPath),
                SelectTarget(OpenTarget.Recipe),
                CaptureListing(app, checks, ["f.yaml"], ["a.csv", "b.json", "e.jsonl"]),
                PressBack(),
                CaptureListing(app, checks, ["d.yaml"], ["c.csv"]),
                PressBack(),
                CaptureListing(app, checks, ["f.yaml"], ["a.csv", "b.json", "e.jsonl"]),
                Finish(app)));

            // Assert
            checks.Should().HaveCount(3).And.OnlyContain(check => check.Absent.All(name => !check.Screen.Contains(name, StringComparison.Ordinal)));
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task ShowAsync_AfterSwitchingTargetAtFilesystemRoot_KeepsRootShown()
    {
        // Arrange
        string rootPath = Path.GetPathRoot(_csvFile) ?? throw new InvalidOperationException("the test file has no root");
        string shownPath = string.Empty;
        await using LivePumpTestSession<LiveTestContext<FileDialogHandler>> session = await StartSessionWithCsvOpenAsync();

        // Act
        await session.InvokeAsync((app, ctx) => RunOpenDialogStepsAsync(
            app,
            ctx.Handler,
            SetPath(rootPath),
            SelectTarget(OpenTarget.Recipe),
            dialog =>
            {
                shownPath = dialog.Path;
                return true;
            },
            Finish(app)));

        // Assert
        shownPath.Should().Be(rootPath);
    }

    private static string ScreenText(IApplication app)
    {
        Cell[,] contents = app.Driver?.Contents ?? throw new InvalidOperationException("no screen contents");
        StringBuilder text = new();
        for (int row = 0; row < contents.GetLength(0); row++)
        {
            for (int col = 0; col < contents.GetLength(1); col++)
            {
                text.Append(contents[row, col].Grapheme);
            }

            text.AppendLine();
        }

        return text.ToString();
    }
}

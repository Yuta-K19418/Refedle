using Refedle.App.Tui.Workers;
using Refedle.App.Tui.Workers.Schema;
using Refedle.Engine;
using Refedle.Engine.IO;
using Refedle.Engine.IO.JsonObject;
using Refedle.Engine.Models;
using Refedle.Engine.Types;
using Terminal.Gui.App;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Refedle.App.Tui.UI;

/// <summary>
/// Handles the Open dialog, which loads the chosen path as a data file or as a recipe.
/// </summary>
internal sealed class FileDialogHandler
{
    // Id Terminal.Gui gives the container of the file list inside FileDialog.
    private const string FileListContainerId = "_tableViewContainer";

    private readonly IApplication _app;
    private readonly AppState _state;
    private readonly ViewManager _viewManager;
    private readonly Action<IRowIndexer> _onIndexerStart;
    private readonly Action _stopIndexing;
    private readonly Func<string, ISchemaScanner> _scannerFactory;
    private readonly Action<string> _onFilePathChanged;
    private readonly RecipeCommandHandler _recipeCommandHandler;
    private readonly Func<string, CancellationToken, Task<IReadOnlyList<JsonObjectEntry>>> _scanJsonObject;

    internal FileDialogHandler(
        IApplication app,
        AppState state,
        ViewManager viewManager,
        Action<IRowIndexer> onIndexerStart,
        Action stopIndexing,
        Func<string, ISchemaScanner> scannerFactory,
        Action<string> onFilePathChanged,
        RecipeCommandHandler recipeCommandHandler,
        Func<string, CancellationToken, Task<IReadOnlyList<JsonObjectEntry>>> scanJsonObject)
    {
        ArgumentNullException.ThrowIfNull(scannerFactory);
        ArgumentNullException.ThrowIfNull(onFilePathChanged);
        ArgumentNullException.ThrowIfNull(scanJsonObject);

        _app = app;
        _state = state;
        _viewManager = viewManager;
        _onIndexerStart = onIndexerStart;
        _stopIndexing = stopIndexing;
        _scannerFactory = scannerFactory;
        _onFilePathChanged = onFilePathChanged;
        _recipeCommandHandler = recipeCommandHandler;
        _scanJsonObject = scanJsonObject;
    }

    internal async Task ShowAsync()
    {
        OpenDialogTargetFilter targetFilter = new();
        OpenDialog dialog = new() { Title = "Open File" };
        targetFilter.Attach(dialog);

        // A recipe applies to an open data file, so the choice is offered only while one is open.
        OptionSelector? targetSelector = string.IsNullOrWhiteSpace(_state.CurrentFilePath)
            ? null
            : new()
            {
                Labels = ["Data", "Recipe"],
                Value = (int)OpenTarget.DataFile,
                Orientation = Orientation.Horizontal,
                X = 1,
                Y = Pos.AnchorEnd(1),
            };
        if (targetSelector is not null)
        {
            // The dialog's file list fills the whole content area; leave the bottom row to the selector.
            dialog.SubViews.Single(static v => v.Id == FileListContainerId).Height = Dim.Fill(1);
            dialog.Add(targetSelector);
            targetSelector.ValueChanged += (_, e) => targetFilter.Apply(dialog, (OpenTarget)(e.NewValue ?? (int)OpenTarget.DataFile));
        }

        // Modal dialog: the continuation feeds dialog.Path into HandleFileSelectedAsync, whose
        // prologue mutates AppState without app.Invoke, so it must stay on the UI thread.
        await _app.RunAsync(dialog, _state.Cts.Token, errorHandler: null).ConfigureAwait(true);

        if (dialog.Canceled || string.IsNullOrEmpty(dialog.Path))
        {
            return;
        }

        await HandleSelectedAsync(dialog.Path, (OpenTarget)(targetSelector?.Value ?? (int)OpenTarget.DataFile)).ConfigureAwait(false);
    }

    internal async Task HandleSelectedAsync(string path, OpenTarget target)
    {
        if (target == OpenTarget.Recipe)
        {
            await _recipeCommandHandler.LoadFromPathAsync(path, _state.Cts.Token).ConfigureAwait(false);
            return;
        }

        await HandleFileSelectedAsync(path).ConfigureAwait(false);
    }

    /// <summary>
    /// Opens a data file: starts a new file session for it and loads its view.
    /// </summary>
    /// <param name="path">The data file to open.</param>
    /// <returns>
    /// The token of the file session started for <paramref name="path"/>, already canceled when
    /// another file was opened during the load; <c>null</c> when no session was started.
    /// </returns>
    internal async Task<CancellationToken?> HandleFileSelectedAsync(string path)
    {
        Result<DataFormat> detectionResult = FormatDetector.DetectInputFile(path);
        if (detectionResult.IsFailure)
        {
            _viewManager.ShowError(detectionResult.Error);
            return null;
        }

        DataFormat format = detectionResult.Value;

        // Reset state for new file
        _state.StartNewFile(path);
        // Read before any await: afterwards AppState.Cts may belong to a file opened meanwhile.
        CancellationToken fileSessionToken = _state.Cts.Token;
        _app.Invoke(() => _onFilePathChanged(path));

        await LoadFileAsync(format, path).ConfigureAwait(false);
        return fileSessionToken;
    }

    private async Task LoadFileAsync(DataFormat format, string path)
    {
        // JSON Object: scan keys via TopLevelScanner, then switch to tree view directly.
        // No IRowIndexer is needed — keys are not rows.
        if (format == DataFormat.JsonObject)
        {
            await LoadJsonObjectAsync(path).ConfigureAwait(false);
            return;
        }

        // Create indexer from factory
        IRowIndexer indexer = RowIndexerFactory.Create(format, path);

        // SwitchToView(format)
        if (format == DataFormat.Csv)
        {
            await LoadCsvAsync(path, indexer).ConfigureAwait(false);
            return;
        }

        if (format == DataFormat.JsonLines)
        {
            await LoadJsonLinesAsync(indexer).ConfigureAwait(false);
            return;
        }

        if (format == DataFormat.JsonArray)
        {
            await LoadJsonArrayAsync(indexer).ConfigureAwait(false);
            return;
        }

        _onIndexerStart(indexer);
    }

    /// <summary>
    /// Runs <paramref name="action"/> on the UI thread only while the file session the load
    /// started in is still current.
    /// </summary>
    /// <param name="action">The UI update to run.</param>
    /// <param name="sessionToken">The session's token, captured by value when the load started.</param>
    private void InvokeIfSessionCurrent(Action action, CancellationToken sessionToken)
    {
        if (sessionToken.IsCancellationRequested)
        {
            return;
        }

        _app.Invoke(() =>
        {
            // Re-check on the UI thread: the session can be replaced after posting.
            if (sessionToken.IsCancellationRequested)
            {
                return;
            }

            action();
        });
    }

    private async Task LoadJsonObjectAsync(string path)
    {
        _stopIndexing();
        _state.BeginJsonObjectLoad();
        // The tree needs every top-level entry, so there is nothing to show until the scan ends.
        _viewManager.SwitchToLoading();

        // Capture by value before the scan: see InvokeIfSessionCurrent.
        CancellationToken sessionToken = _state.Cts.Token;
        try
        {
            IReadOnlyList<JsonObjectEntry> entries = await _scanJsonObject(path, sessionToken).ConfigureAwait(false);
            InvokeIfSessionCurrent(
                () =>
                {
                    _state.EnterJsonObjectTree(entries);
                    _viewManager.SwitchToJsonObjectTree(entries);
                },
                sessionToken);
        }
        catch (OperationCanceledException) { /* file reloaded before scan completed */ }
        catch (Exception ex)
        {
            InvokeIfSessionCurrent(
                () => _viewManager.ShowError($"Error loading JSON Object: {ex.Message}"),
                sessionToken);
        }
    }

    private async Task LoadCsvAsync(string path, IRowIndexer indexer)
    {
        ISchemaScanner schemaScanner = _scannerFactory(path);
        // Capture by value before the scans: RenewCtsWithCancel cancels the CTS when
        // another file loads, and the staleness check needs the token from scan start.
        CancellationToken scanToken = _state.Cts.Token;
        try
        {
            TableSchema schema = await schemaScanner.InitialScanAsync().ConfigureAwait(false);

            // Skip UI posts for an already-cancelled scan; the posted callback re-checks
            // the token because the session can be replaced between posting and execution.
            if (scanToken.IsCancellationRequested)
            {
                return;
            }

            _app.Invoke(() =>
            {
                // Re-check the token on the UI thread: the session can be replaced after posting.
                if (scanToken.IsCancellationRequested)
                {
                    return;
                }

                if (schema.Columns.Count == 0)
                {
                    _viewManager.ShowError("File contains no data");
                    return;
                }

                _state.CompleteCsvLoad(indexer, schema);

                _viewManager.SwitchToCsvTable(indexer, schema);

                Task indexingCompleted = IndexingCompletion.WhenCompletedAsync(indexer);
                _ = BackgroundSchemaRefiner.StartAsync(
                    _state, schemaScanner, schema, _app.Invoke, indexingCompleted, scanToken);

                _onIndexerStart(indexer);
            });
        }
        catch (Exception ex)
        {
            // Suppress errors from a scan whose session was already replaced; the posted
            // callback re-checks the token so a switch between posting and execution is also covered.
            if (scanToken.IsCancellationRequested)
            {
                return;
            }

            _app.Invoke(() =>
            {
                // Re-check the token on the UI thread: the session can be replaced after posting.
                if (scanToken.IsCancellationRequested)
                {
                    return;
                }

                _viewManager.ShowError($"Error scanning CSV: {ex.Message}");
            });
        }
    }

    private async Task LoadJsonLinesAsync(IRowIndexer indexer)
    {
        // Capture by value before waiting for the first checkpoint: see InvokeIfSessionCurrent.
        CancellationToken sessionToken = _state.Cts.Token;
        try
        {
            _state.BeginIndexedTreeLoad(indexer);

            TaskCompletionSource tcs = new(
                TaskCreationOptions.RunContinuationsAsynchronously);
            indexer.FirstCheckpointReached += () => tcs.TrySetResult();

            _onIndexerStart(indexer);
            await tcs.Task.ConfigureAwait(false);

            InvokeIfSessionCurrent(
                () =>
                {
                    // The error screen for a failed index may already be shown; do not replace it.
                    if (indexer.IndexingStatus is IndexingFailed)
                    {
                        return;
                    }

                    _state.EnterJsonLinesTree();
                    _viewManager.SwitchToJsonLinesTree(indexer);
                },
                sessionToken);
        }
        catch (Exception ex)
        {
            InvokeIfSessionCurrent(
                () => _viewManager.ShowError($"Error loading JSON Lines: {ex.Message}"),
                sessionToken);
        }
    }

    private async Task LoadJsonArrayAsync(IRowIndexer indexer)
    {
        // Capture by value before waiting for the first checkpoint: see InvokeIfSessionCurrent.
        CancellationToken sessionToken = _state.Cts.Token;
        try
        {
            _state.BeginIndexedTreeLoad(indexer);

            TaskCompletionSource tcs = new(
                TaskCreationOptions.RunContinuationsAsynchronously);
            indexer.FirstCheckpointReached += () => tcs.TrySetResult();

            _onIndexerStart(indexer);
            await tcs.Task.ConfigureAwait(false);

            InvokeIfSessionCurrent(
                () =>
                {
                    // The error screen for a failed index may already be shown; do not replace it.
                    if (indexer.IndexingStatus is IndexingFailed)
                    {
                        return;
                    }

                    _state.EnterJsonArrayTree();
                    _viewManager.SwitchToJsonArrayTree(indexer);
                },
                sessionToken);
        }
        catch (Exception ex)
        {
            InvokeIfSessionCurrent(
                () => _viewManager.ShowError($"Error loading JSON Array: {ex.Message}"),
                sessionToken);
        }
    }
}

using System.Diagnostics;
using Refedle.App.Tui.UI.Views;
using Refedle.App.Tui.Workers;
using Refedle.Engine;
using Refedle.Engine.IO;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonObject;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Refedle.App.Tui.UI;

/// <summary>
/// Manages the active content view inside a Terminal.Gui <see cref="Window"/>.
/// Reads Engine-layer objects from <see cref="AppState"/> and switches the visible view accordingly.
/// Has no dependency on the Engine layer directly.
/// </summary>
/// <remarks>
/// Threading contract: all ViewManager state — including the filter-scan session state
/// owned by the <see cref="FilterScanManager"/> (the session, its staged table view and
/// the session CTS cancel/dispose) and the lazy-scan state owned by the
/// <see cref="LazyFilterScanTracker"/> — is UI-thread exclusive. Every synchronous entry
/// point (<see cref="SwitchToFocusedTable"/>, the other
/// view switches, <see cref="Dispose"/>, …) must be called on the UI thread.
/// The only exceptions are the asynchronous entry points (for example
/// <see cref="FullAggregationDrillDownAsync(FullAggregationDrillDownRequest, int, CancellationToken)"/>,
/// reached from recipe replay after <c>ConfigureAwait(false)</c>): unless documented otherwise, they
/// may be called off the UI thread, run their background work there, and apply every state and view
/// change inside a UI-thread dispatcher callback.
/// The injected dispatchers must execute the given action on the UI thread;
/// they are also how worker-thread notifications re-enter, and do not relax the contract for
/// synchronous entry points.
/// </remarks>
internal sealed class ViewManager : IDisposable
{
    private readonly AppState _state;
    private readonly ModeController _modeController;
    private readonly Action<Action> _uiThreadInvoke;
    private readonly BreadcrumbPresenter _breadcrumb;
    private readonly ContentViewHost _contentHost;
    private readonly StatusBarPresenter _statusBar;
    private readonly TableViewFactory _tableViewFactory;
    private readonly FilterScanManager _filterScanManager;
    private readonly LazyFilterScanTracker _lazyFilterScanTracker;
    private readonly DrillDownScanManager _drillDownScanManager;
    private bool _disposed;

    internal ViewManager(
        Window container,
        AppState state,
        ModeController modeController,
        IFilterScanRunner filterScanRunner,
        Action<Action> uiThreadInvoke,
        Func<Action, Task> uiThreadInvokeAsync)
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(modeController);
        ArgumentNullException.ThrowIfNull(filterScanRunner);
        ArgumentNullException.ThrowIfNull(uiThreadInvoke);
        ArgumentNullException.ThrowIfNull(uiThreadInvokeAsync);
        _state = state;
        _modeController = modeController;
        _uiThreadInvoke = uiThreadInvoke;
        _breadcrumb = new BreadcrumbPresenter(state);
        _contentHost = new ContentViewHost(_breadcrumb.View);
        container.Add(_breadcrumb.View, _contentHost.Container);
        _statusBar = new StatusBarPresenter(
            container, state, GetCurrentView, IsFilterScanRunning, () => IsDrillDownScanRunning);
        _tableViewFactory = new TableViewFactory(
            state,
            uiThreadInvoke,
            GetCurrentView,
            new LazyTransformerRebuilder(state, GetCurrentView),
            HandleMorphAction,
            ShowRowReadError);
        // Narrow delegates keep FilterScanManager decoupled from ViewManager itself while
        // it drives the content view, status bar and error display on the UI thread.
        _filterScanManager = new FilterScanManager(
            filterScanRunner,
            uiThreadInvoke,
            () => state.Cts.Token,
            _tableViewFactory.CreateFocusedTableView,
            SwapView,
            RefreshStatusBarHints,
            ShowError,
            _contentHost.Container);
        // Same decoupling for the lazy scan of the CSV / JSON Lines table views. The scan
        // overlay rides the content container, whose content size is its viewport, so it
        // stays in the visible area regardless of the table's row count.
        _lazyFilterScanTracker = new LazyFilterScanTracker(
            filterScanRunner,
            uiThreadInvoke,
            () => state.Cts.Token,
            RefreshStatusBarHints,
            ShowError,
            _contentHost.Container,
            GetCurrentView);
        _drillDownScanManager = new DrillDownScanManager(
            uiThreadInvoke,
            uiThreadInvokeAsync,
            SwapView,
            RefreshStatusBarHints,
            ShowError,
            RestoreViewBeforeDrillDownScan);
    }

    /// <summary>
    /// Raised on the UI thread whenever the content view is replaced. The argument is whether the
    /// row-indexing progress overlay may be shown: it is hidden during a DrillDown scan and while
    /// the resulting table is displayed.
    /// </summary>
    internal event Action<bool>? IndexingProgressVisibilityChanged;

    /// <summary>
    /// Refreshes the status bar hints based on the current application state.
    /// When indexing is complete, also shows an item count label at the right edge, except on the error view.
    /// </summary>
    internal void RefreshStatusBarHints() => _statusBar.Refresh();

    /// <summary>
    /// Gets whether a Full Aggregation DrillDown scan is pending. Input that would leave the scan's
    /// loading view is ignored meanwhile. Must be read on the UI thread.
    /// </summary>
    internal bool IsDrillDownScanRunning => _drillDownScanManager.IsScanRunning;

    private bool IsFilterScanRunning() =>
        _filterScanManager.IsScanRunning || _lazyFilterScanTracker.IsRunningForCurrentView;

    /// <summary>
    /// Updates the breadcrumb bar to reflect the current location and stores it on <see cref="AppState"/>.
    /// </summary>
    /// <param name="path">The ordered path segments from root to the current location.</param>
    /// <param name="collapseIndices">
    /// When <c>true</c>, array indices render as <c>"[*]"</c> (Full Aggregation DrillDown).
    /// </param>
    internal void UpdateBreadcrumb(IReadOnlyList<KeyPathSegment> path, bool collapseIndices) =>
        _breadcrumb.Update(path, collapseIndices);

    /// <summary>
    /// Blanks the breadcrumb bar and resets <see cref="AppState.CurrentKeyPath"/> for modes with no
    /// JSON hierarchy. Unlike <see cref="UpdateBreadcrumb"/> with an empty path, this does not
    /// render <c>"root"</c>.
    /// </summary>
    internal void ClearBreadcrumb() => _breadcrumb.Clear();

    /// <summary>
    /// Toggles between JSON Lines Tree and Table view modes.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    internal async Task ToggleJsonLinesModeAsync()
    {
        Result result = await _modeController.ToggleJsonLinesModeAsync().ConfigureAwait(false);

        _uiThreadInvoke(() =>
        {
            if (result.IsFailure)
            {
                ShowError(result.Error);
                return;
            }

            if (_state.CurrentMode == ViewMode.JsonLinesTree && _state.RowIndexer is not null)
            {
                SwitchToJsonLinesTree(_state.RowIndexer);
                return;
            }

            if (
                _state.CurrentMode == ViewMode.JsonLinesTable
                && _state.RowIndexer is not null
                && _state.Schema is not null)
            {
                SwitchToJsonLinesTableView(_state.RowIndexer, _state.Schema);
            }
        });
    }

    /// <summary>
    /// Toggles between JSON Array Tree and Table view modes.
    /// Table view is not supported; returns a completed task immediately.
    /// </summary>
    /// <returns>A completed task.</returns>
    internal Task ToggleJsonArrayModeAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Switches the content area to the full-screen loading message, shown while a file has
    /// nothing to display until it is fully read.
    /// </summary>
    internal void SwitchToLoading()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ClearBreadcrumb();
        SwapView(LoadingView.Create("Loading…"));
        RefreshStatusBarHints();
    }

    /// <summary>
    /// Switches the content area to the initial file-selection prompt.
    /// </summary>
    internal void SwitchToFileSelection()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ClearBreadcrumb();
        SwapView(Views.FileSelectionView.Create());
        RefreshStatusBarHints();
    }

    /// <summary>
    /// Switches the content area to the virtualized CSV table view.
    /// Wraps the source with <see cref="Views.LazyTransformer"/> when the Action Stack is non-empty.
    /// </summary>
    /// <param name="indexer">The CSV row indexer for the loaded file.</param>
    /// <param name="schema">The detected table schema.</param>
    internal void SwitchToCsvTable(IRowIndexer indexer, TableSchema schema)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(indexer);
        ArgumentNullException.ThrowIfNull(schema);
        ClearBreadcrumb();

        TableViewResult table = _tableViewFactory.CreateCsvTable(indexer, schema);
        SwapView(table.View);
        table.View.SetFocus();
        StartLazyFilterScan(table.Source, table.View, indexer);
    }

    /// <summary>
    /// Switches the content area to the JSON Lines hierarchical tree view.
    /// </summary>
    /// <param name="indexer">The JSON Lines row indexer for the loaded file.</param>
    internal void SwitchToJsonLinesTree(IRowIndexer indexer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(indexer);

        JsonLinesTreeView view = Views.JsonLinesTreeView.Create(
            indexer,
            () => _ = ToggleJsonLinesModeAsync(),
            path => UpdateBreadcrumb(path, collapseIndices: false),
            _uiThreadInvoke);
        UpdateBreadcrumb([], collapseIndices: false);
        SwapView(view);
        RefreshStatusBarHints();
    }

    /// <summary>
    /// Switches the content area to the JSON Array hierarchical tree view.
    /// </summary>
    /// <param name="indexer">The JSON Array row indexer for the loaded file.</param>
    internal void SwitchToJsonArrayTree(IRowIndexer indexer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(indexer);

        JsonArrayTreeView view = Views.JsonArrayTreeView.Create(
            indexer,
            () => _ = ToggleJsonArrayModeAsync(),
            path => UpdateBreadcrumb(path, collapseIndices: false),
            _uiThreadInvoke);
        UpdateBreadcrumb([], collapseIndices: false);
        SwapView(view);
        RefreshStatusBarHints();
    }

    /// <summary>
    /// Switches the content area to the JSON Object hierarchical tree view.
    /// Table mode is not supported for JSON Object; a no-op callback is passed inline.
    /// </summary>
    /// <param name="entries">
    /// The key-value pairs returned by <see cref="Engine.IO.JsonObject.TopLevelScanner.Scan"/>.
    /// </param>
    internal void SwitchToJsonObjectTree(
        IReadOnlyList<JsonObjectEntry> entries)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(entries);
        JsonObjectTreeView view = Views.JsonObjectTreeView.Create(
            entries,
            static () => { },
            path => UpdateBreadcrumb(path, collapseIndices: false));
        UpdateBreadcrumb([], collapseIndices: false);
        SwapView(view);
        RefreshStatusBarHints();
    }

    /// <summary>
    /// Switches the content area to the JSON Lines table view.
    /// Wraps the source with <see cref="Views.LazyTransformer"/> when the Action Stack is non-empty.
    /// Registers <see cref="AppState.OnSchemaRefined"/> for background schema updates.
    /// </summary>
    /// <param name="indexer">The JSON Lines row indexer for the loaded file.</param>
    /// <param name="schema">The detected table schema.</param>
    internal void SwitchToJsonLinesTableView(IRowIndexer indexer, TableSchema schema)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(indexer);
        ArgumentNullException.ThrowIfNull(schema);
        ClearBreadcrumb();

        TableViewResult table = _tableViewFactory.CreateJsonLinesTable(indexer, schema);
        SwapView(table.View);
        table.View.SetFocus();
        StartLazyFilterScan(table.Source, table.View, indexer);
    }

    private void StartLazyFilterScan(IExtendedTableSource source, MorphTableView view, IRowIndexer rowIndexer)
    {
        // Started before the refresh so the label stays hidden until the scan completes. The
        // scan itself waits for the row index via the injected completion task.
        if (source is Views.LazyTransformer { FilterRowIndexer: { } filterIndexer })
        {
            // The discarded task is the deferred start; its outcome re-enters via the tracker.
            _ = _lazyFilterScanTracker.StartScanAsync(
                filterIndexer,
                view,
                IndexingCompletion.WhenCompletedAsync(rowIndexer));
        }

        RefreshStatusBarHints();
    }

    /// <summary>
    /// Refreshes the current table view by re-invoking the appropriate <c>SwitchTo*</c> method.
    /// Called after a morph action is added to <see cref="AppState.ActionStack"/> or the active
    /// <see cref="DrillDownState.ActionStack"/> so that <see cref="Views.LazyTransformer"/> or
    /// <see cref="Views.FocusedTableTransformer"/> is reconstructed with the updated stack.
    /// </summary>
    internal void RefreshCurrentTableView()
    {
        switch (_state.CurrentMode)
        {
            case ViewMode.CsvTable when _state.RowIndexer is not null && _state.Schema is not null:
                SwitchToCsvTable(_state.RowIndexer, _state.Schema);
                break;

            case ViewMode.JsonLinesTable
                when _state.RowIndexer is not null && _state.Schema is not null:
                SwitchToJsonLinesTableView(_state.RowIndexer, _state.Schema);
                break;

            case ViewMode.FocusedTable when _state.TryGetDrillDown(out DrillDownState? drillDown):
                SwitchToFocusedTable(drillDown);
                break;

            default:
                // Reached from mode-independent callers (e.g. global "clear actions" shortcut,
                // recipe load) when the current view isn't a table (tree view, file selection, etc.);
                // no-op preserves the existing view instead of crashing.
                break;
        }
    }

    /// <summary>
    /// Handles a column morphing action from a table view.
    /// Appends the action to the stack and refreshes the current view.
    /// </summary>
    /// <param name="action">The morph action to apply.</param>
    private void HandleMorphAction(IMorphAction action)
    {
        if (_state.TryGetDrillDown(out _))
        {
            _state.AddDrillDownAction(action);
            RefreshCurrentTableView();
            return;
        }

        _state.AddMorphAction(action);
        RefreshCurrentTableView();
    }

    /// <summary>
    /// Displays an error message in a placeholder view. A pending DrillDown scan is abandoned, and one
    /// requested but not yet showing its loading view never starts, so neither can replace the message.
    /// </summary>
    /// <param name="message">The error message to display.</param>
    internal void ShowError(string message)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrEmpty(message);

        _drillDownScanManager.Abandon();
        _state.EnterErrorView();
        PlaceholderView view = Views.PlaceholderView.Create(_state);
        view.Text = message;
        SwapView(view);
        RefreshStatusBarHints();
    }

    // Raised while the table is drawing, so the view swap is queued until the draw has finished.
    // A view that was replaced in the meantime must not replace its successor.
    private void ShowRowReadError(View? erroredView, string message, CancellationToken sessionToken)
    {
        if (_disposed
            || sessionToken.IsCancellationRequested
            || _state.CurrentMode is not ViewMode.CsvTable
            || !ReferenceEquals(GetCurrentView(), erroredView))
        {
            return;
        }

        ShowError($"Error reading CSV: {message}");
    }

    private void SwapView(View newView)
    {
        // Replacing the content view orphans a running filter scan.
        _filterScanManager.Cancel();
        // Retire the lazy scan's overlay before the scan's view goes away, so it cannot
        // linger over the next content view; its host container survives the swap.
        _lazyFilterScanTracker.Detach();

        _contentHost.Replace(newView);
        IndexingProgressVisibilityChanged?.Invoke(!_drillDownScanManager.IsScanRunningForCurrentFile && !_state.TryGetDrillDown(out _));
    }

    /// <summary>
    /// Gets the current view.
    /// </summary>
    /// <returns>The current <see cref="View"/>, or <c>null</c>.</returns>
    internal View? GetCurrentView() => _contentHost.CurrentView;

    /// <summary>
    /// Gets the current status bar.
    /// </summary>
    /// <returns>The current <see cref="StatusBar"/>, or <c>null</c>.</returns>
    internal StatusBar? GetCurrentStatusBar() => _statusBar.GetCurrentStatusBar();

    /// <summary>
    /// Orchestrates the Single DrillDown transition: delegates schema extraction to ModeController,
    /// then switches to FocusedTable view on the UI thread.
    /// </summary>
    internal void DrillDown(SingleDrillDownRequest request)
    {
        Result result = _modeController.DrillDown(request);

        _uiThreadInvoke(() =>
        {
            if (result.IsFailure)
            {
                ShowError(result.Error);
                return;
            }

            if (!_state.TryGetDrillDown(out DrillDownState? drillDown))
            {
                throw new UnreachableException(
                    "ModeController.DrillDown must set DrillDown state on success.");
            }

            UpdateBreadcrumb(request.KeyPath, collapseIndices: false);
            SwitchToFocusedTable(drillDown);
        });
    }

    /// <summary>
    /// Orchestrates the Full Aggregation DrillDown transition: offloads file scan to a background thread
    /// via ModeController, then applies state and switches to FocusedTable view on the UI thread.
    /// A loading view replaces the content while the scan runs. A scan that throws shows the error and
    /// is not rethrown. A canceled scan rethrows, unless <see cref="CancelDrillDownScan"/> or
    /// <see cref="ShowError"/> abandoned it.
    /// Nothing changes when <paramref name="fileSessionToken"/> is already canceled, or when
    /// <see cref="ShowError"/> is called after this call but before the loading view is shown.
    /// The scan's outcome is discarded when the token is canceled later.
    /// Must be called on the UI thread.
    /// </summary>
    /// <param name="request">The DrillDown to perform.</param>
    /// <param name="fileSessionToken">The token of the file session the request was made for.</param>
    internal ValueTask FullAggregationDrillDownAsync(
        FullAggregationDrillDownRequest request,
        CancellationToken fileSessionToken) =>
        FullAggregationDrillDownAsync(request, _state.ShownErrorCount, fileSessionToken);

    /// <summary>
    /// Same as <see cref="FullAggregationDrillDownAsync(FullAggregationDrillDownRequest, CancellationToken)"/>
    /// for a DrillDown requested earlier, such as by a recipe: an error shown since then also stops it.
    /// Unlike that overload, this one may be called off the UI thread.
    /// </summary>
    /// <param name="request">The DrillDown to perform.</param>
    /// <param name="shownErrorCountAtRequest">
    /// <see cref="AppState.ShownErrorCount"/> read when the DrillDown was requested.
    /// </param>
    /// <param name="fileSessionToken">The token of the file session the request was made for.</param>
    internal ValueTask FullAggregationDrillDownAsync(
        FullAggregationDrillDownRequest request,
        int shownErrorCountAtRequest,
        CancellationToken fileSessionToken) =>
        _drillDownScanManager.RunAsync(
            scanToken => _modeController.FullAggregationDrillDownAsync(request, scanToken),
            result => ApplyFullAggregationDrillDown(request.KeyPath, result),
            () => _state.ShouldKeepErrorView(shownErrorCountAtRequest),
            fileSessionToken);

    /// <summary>
    /// Cancels the pending DrillDown scan at the user's request and rebuilds the view it was started
    /// from. Does nothing when no scan is pending. Must be called on the UI thread.
    /// </summary>
    internal void CancelDrillDownScan()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _drillDownScanManager.Cancel();
    }

    private void ApplyFullAggregationDrillDown(IReadOnlyList<KeyPathSegment> keyPath, Result<DrillDownState> result)
    {
        // DrillDownScanManager drops results after disposal. Should a call still arrive then, fail here:
        // state is written below before SwitchToFocusedTable reaches its own guard.
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (result.IsFailure)
        {
            ShowError(result.Error);
            return;
        }

        _state.EnterFocusedTable(result.Value);
        UpdateBreadcrumb(keyPath, collapseIndices: true);
        SwitchToFocusedTable(result.Value);
    }

    // CurrentMode is unchanged by the loading view, so it names the view the scan was started from.
    private void RestoreViewBeforeDrillDownScan()
    {
        IReadOnlyList<KeyPathSegment> keyPath = _state.CurrentKeyPath;

        switch (_state.CurrentMode)
        {
            case ViewMode.JsonLinesTree when _state.RowIndexer is not null:
                SwitchToJsonLinesTree(_state.RowIndexer);
                // Rebuilding a tree resets the breadcrumb, which a canceled scan must not change.
                UpdateBreadcrumb(keyPath, collapseIndices: false);
                break;

            case ViewMode.JsonArrayTree when _state.RowIndexer is not null:
                SwitchToJsonArrayTree(_state.RowIndexer);
                UpdateBreadcrumb(keyPath, collapseIndices: false);
                break;

            case ViewMode.JsonLinesTable or ViewMode.FocusedTable:
                RefreshCurrentTableView();
                break;

            // A recipe can be loaded while an error is shown; its message is not kept anywhere.
            case ViewMode.PlaceholderView:
                SwapView(Views.PlaceholderView.Create(_state));
                RefreshStatusBarHints();
                break;

            case ViewMode.FileSelection:
                SwitchToFileSelection();
                break;

            default:
                throw new UnreachableException("A DrillDown scan cannot be started from this view mode.");
        }
    }

    /// <summary>
    /// Creates FocusedTableSource and FocusedTableView, then switches to the FocusedTable view.
    /// Wraps the source with <see cref="Views.FocusedTableTransformer"/> when the Action Stack is non-empty.
    /// With an active filter, the table starts with the column names only and grows while the
    /// background scan runs, with a progress overlay until it completes.
    /// Must be called on the UI thread (see the class threading contract).
    /// </summary>
    internal void SwitchToFocusedTable(DrillDownState drillDown)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        IExtendedTableSource source = TableViewFactory.CreateFocusedSource(drillDown);

        TableStyle style = new() { AlwaysShowHeaders = true };
        _state.SetSchemaRefinedCallback(null);

        if (source is Views.FocusedTableTransformer
            {
                FilterRowIndexer: Views.FocusedTableFilterRowIndexer indexer,
            } transformer)
        {
            _filterScanManager.StartScan(transformer, indexer, style);
            return;
        }

        FocusedTableView view = _tableViewFactory.CreateFocusedTableView(source, style);
        view.SetSelection(0, 0, false);
        view.Update();
        SwapView(view);
        view.SetFocus();
        RefreshStatusBarHints();
    }

    /// <summary>
    /// Returns from <see cref="ViewMode.FocusedTable"/> to the active DrillDown's previous tree mode
    /// (the tree it was entered from, else the file format's tree), rebuilding that tree from its
    /// cached backing data on <see cref="AppState"/>. A no-op when there is no active DrillDown session.
    /// </summary>
    internal void ReturnFromDrillDown()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_state.TryGetDrillDown(out DrillDownState? drillDown))
        {
            return;
        }

        _state.ExitFocusedTable(drillDown.PreviousMode);

        switch (drillDown.PreviousMode)
        {
            case ViewMode.JsonLinesTree when _state.RowIndexer is not null:
                SwitchToJsonLinesTree(_state.RowIndexer);
                break;

            case ViewMode.JsonArrayTree when _state.RowIndexer is not null:
                SwitchToJsonArrayTree(_state.RowIndexer);
                break;

            case ViewMode.JsonObjectTree when _state.JsonObjectEntries is not null:
                SwitchToJsonObjectTree(_state.JsonObjectEntries);
                break;

            default:
                throw new UnreachableException(
                    "DrillDownState.PreviousMode must be a tree mode with its backing data still cached on AppState.");
        }
    }

    /// <inheritdoc/>
    /// <remarks>Must be called on the UI thread (see the class threading contract).</remarks>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _drillDownScanManager.Dispose();
        _filterScanManager.Dispose();
        _lazyFilterScanTracker.Dispose();
        _statusBar.RemoveItemCountLabel();
        _contentHost.Dispose();
    }
}

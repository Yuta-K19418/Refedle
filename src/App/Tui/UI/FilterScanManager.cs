using Refedle.App.Tui.UI.Views;
using Refedle.App.Tui.Workers;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Refedle.App.Tui.UI;

/// <summary>
/// Owns the FocusedTable filter-scan session: it shows the table view at once, grows its rows
/// while the scan runs, handles progress/failure/completion, and cancels the scan when the
/// content view is replaced. <see cref="ViewManager"/> drives it through
/// <see cref="StartScan"/>, <see cref="Cancel"/> and <see cref="Dispose"/>.
/// </summary>
/// <remarks>
/// Threading contract: all FilterScanManager state is UI-thread exclusive. Worker
/// progress/completion notifications re-enter through the injected UI-thread dispatcher
/// before they touch session state; see <see cref="ViewManager"/> for the full contract.
/// </remarks>
internal sealed class FilterScanManager : IDisposable
{
    private readonly IFilterScanRunner _filterScanRunner;
    private readonly Action<Action> _uiThreadInvoke;
    private readonly Func<CancellationToken> _parentToken;
    private readonly Func<IExtendedTableSource, TableStyle, FocusedTableView> _createFocusedTableView;
    private readonly Action<View> _swapView;
    private readonly Action _refreshStatusBarHints;
    private readonly Action<string> _showError;
    private readonly View _overlayHost;
    private readonly FilterScanProgressOverlay _overlay = new();
    private FilterScanSession? _session;

    internal FilterScanManager(
        IFilterScanRunner filterScanRunner,
        Action<Action> uiThreadInvoke,
        Func<CancellationToken> parentToken,
        Func<IExtendedTableSource, TableStyle, FocusedTableView> createFocusedTableView,
        Action<View> swapView,
        Action refreshStatusBarHints,
        Action<string> showError,
        View overlayHost)
    {
        ArgumentNullException.ThrowIfNull(filterScanRunner);
        ArgumentNullException.ThrowIfNull(uiThreadInvoke);
        ArgumentNullException.ThrowIfNull(parentToken);
        ArgumentNullException.ThrowIfNull(createFocusedTableView);
        ArgumentNullException.ThrowIfNull(swapView);
        ArgumentNullException.ThrowIfNull(refreshStatusBarHints);
        ArgumentNullException.ThrowIfNull(showError);
        ArgumentNullException.ThrowIfNull(overlayHost);

        _filterScanRunner = filterScanRunner;
        _uiThreadInvoke = uiThreadInvoke;
        _parentToken = parentToken;
        _createFocusedTableView = createFocusedTableView;
        _swapView = swapView;
        _refreshStatusBarHints = refreshStatusBarHints;
        _showError = showError;
        _overlayHost = overlayHost;
    }

    /// <summary>Gets a value indicating whether a filter scan is currently running.</summary>
    internal bool IsScanRunning => _session is not null;

    /// <summary>
    /// Shows the table view for <paramref name="source"/> and starts the background filter scan.
    /// Progress callbacks grow the visible rows until the scan completes.
    /// Runs on the UI thread; worker notifications are marshaled back through the
    /// UI-thread dispatcher before they touch any session state.
    /// </summary>
    internal void StartScan(FocusedTableTransformer source, FocusedTableFilterRowIndexer indexer, TableStyle style)
    {
        FocusedTableView tableView = _createFocusedTableView(source, style);
        tableView.SetSelection(0, 0, false);
        tableView.Update();
        // Swapped before this scan's session exists: the swap cancels only the previous scan.
        _swapView(tableView);
        tableView.SetFocus();

        CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(_parentToken());
        // Evaluated when a queued UI callback runs, not when it is created. Cancellation keeps
        // IsCancellationRequested readable after the CTS is disposed.
        bool IsScanCurrent() => ReferenceEquals(_session?.Cts, cts) && !cts.IsCancellationRequested;
        Action<int, int> progressHandler = (scannedRows, totalRows) =>
            _uiThreadInvoke(() => HandleProgress(IsScanCurrent, scannedRows, totalRows));
        FilterScanSession session = new(cts, indexer, tableView, progressHandler);

        indexer.ProgressChanged += progressHandler;
        _session = session;
        // The host's content size is its viewport; on the table view the anchored overlay would
        // follow the row count and leave the viewport. Added after the table, so it draws over it.
        _overlay.Show(_overlayHost);
        // Refreshed once the session is registered so the item count label stays hidden during the scan.
        _refreshStatusBarHints();

        _ = RunScanAsync(session, IsScanCurrent);
    }

    /// <summary>
    /// Stops a running scan on the UI thread by disposing its session (unsubscribe, CTS cancel +
    /// dispose) and dismissing the overlay; a no-op with no running scan. The table view owns the
    /// transformer and disposes it when the view is replaced.
    /// </summary>
    internal void Cancel()
    {
        FilterScanSession? session = _session;
        _session = null;
        _overlay.Dismiss();
        session?.Dispose();
    }

    /// <summary>
    /// Runs the background scan and queues its completion or failure to the UI thread. The
    /// token is read before the first await, before any cancellation can dispose the CTS.
    /// <paramref name="isScanCurrent"/> is evaluated when a queued UI callback runs.
    /// </summary>
    private async Task RunScanAsync(FilterScanSession session, Func<bool> isScanCurrent)
    {
        CancellationToken token = session.Cts.Token;

        try
        {
            await _filterScanRunner.RunAsync(session.Indexer, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            _uiThreadInvoke(() => FailScan(isScanCurrent, exception));
            return;
        }

        _uiThreadInvoke(() => CompleteScan(isScanCurrent));
    }

    /// <summary>
    /// Applies a scan fault on the UI thread: retires the session like the cancelled path and
    /// shows the error placeholder. Discards the fault of a session that is no longer current
    /// or was already canceled.
    /// </summary>
    private void FailScan(Func<bool> isScanCurrent, Exception exception)
    {
        if (!isScanCurrent())
        {
            return;
        }

        Cancel();
        _showError($"Filter scan failed: {exception.Message}");
    }

    /// <summary>
    /// Applies a progress tick on the UI thread. Discards ticks from a session that is no
    /// longer current or was already canceled.
    /// </summary>
    private void HandleProgress(Func<bool> isScanCurrent, int scannedRows, int totalRows)
    {
        if (!isScanCurrent() || _session is not { } session)
        {
            return;
        }

        _overlay.Update(scannedRows, totalRows);
        ShowFoundRows(session.TableView);
    }

    // Makes rows found since the last call visible. A selection made while the table had no
    // row points above the first one, so only that case is moved; a row the user chose stays.
    private static void ShowFoundRows(FocusedTableView tableView)
    {
        tableView.Update();
        if (tableView.Table is { Rows: > 0 } && tableView.Value is { SelectedCell: { Y: < 0 } cell })
        {
            tableView.SetSelection(cell.X, 0, false);
            tableView.Update();
        }

        tableView.SetNeedsDraw();
    }

    /// <summary>
    /// Finalizes a scan that ran to completion on the UI thread. Discards the completion of a
    /// canceled session.
    /// </summary>
    private void CompleteScan(Func<bool> isScanCurrent)
    {
        if (!isScanCurrent() || _session is not { } session)
        {
            return;
        }

        _session = null;
        session.Indexer.ProgressChanged -= session.ProgressHandler;
        session.Cts.Dispose();
        _overlay.Dismiss();
        ShowFoundRows(session.TableView);
        _refreshStatusBarHints();
    }

    /// <summary>
    /// Cancels the running scan session (if any) and releases the overlay.
    /// Must be called on the UI thread (see the class threading contract).
    /// </summary>
    public void Dispose()
    {
        Cancel();
        _overlay.Dispose();
    }
}

using Refedle.App.Tui.UI.Views;

namespace Refedle.App.Tui.UI;

/// <summary>
/// State of the FocusedTable filter scan currently attached to the content view.
/// All session state is UI-thread exclusive: the session field of
/// <see cref="FilterScanManager"/> and the session CTS cancel/dispose are touched only on the
/// UI thread, and worker progress/completion notifications re-enter through the UI-thread
/// dispatcher, which serializes them with cancellation.
/// </summary>
internal sealed record FilterScanSession(
    CancellationTokenSource Cts,
    FocusedTableFilterRowIndexer Indexer,
    FocusedTableView TableView,
    Action<int, int> ProgressHandler) : IDisposable
{
    private bool _disposed;

    /// <summary>
    /// Tears the session down for the cancelled path: unsubscribes progress, then cancels and
    /// disposes the CTS. Idempotent. The table view and its transformer belong to the content host.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Indexer.ProgressChanged -= ProgressHandler;
        Cts.Cancel();
        Cts.Dispose();
    }
}

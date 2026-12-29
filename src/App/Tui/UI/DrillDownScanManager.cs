using Refedle.App.Tui.UI.Views;
using Refedle.Engine;
using Terminal.Gui.ViewBase;

namespace Refedle.App.Tui.UI;

/// <summary>
/// Owns the lifecycle of the Full Aggregation DrillDown scan: the pending session, the loading view
/// shown for it, and how it ends by result, failure or cancellation. <see cref="ViewManager"/> drives
/// it through <see cref="RunAsync"/>, <see cref="Cancel"/>, <see cref="Abandon"/> and <see cref="Dispose"/>.
/// </summary>
/// <remarks>
/// Threading contract: all state is UI-thread exclusive, with one exception:
/// <see cref="RunAsync"/> reads the count of <see cref="Abandon"/> calls on its caller's thread,
/// which may not be the UI thread. It changes state only inside the injected UI-thread dispatchers.
/// It awaits the loading view being shown before the scan starts, so every end is handled after it.
/// That wait is canceled when the UI loop stops first: no scan starts and <see cref="RunAsync"/>
/// is canceled.
/// <para>
/// Only one scan is pending at a time: the keys cannot start another while one is
/// pending. The accepted exception is an Open dialog set to Recipe, opened before the startup recipe's scan;
/// then an older scan's view or result can replace the newer scan's screen.
/// </para>
/// </remarks>
internal sealed class DrillDownScanManager : IDisposable
{
    private readonly Action<Action> _uiThreadInvoke;
    private readonly Func<Action, Task> _uiThreadInvokeAsync;
    private readonly Action<View> _swapView;
    private readonly Action _refreshStatusBarHints;
    private readonly Action<string> _showError;
    private readonly Action _restoreViewBeforeScan;
    private DrillDownScanSession? _session;
    private bool _disposed;
    // Written on the UI thread only; RunAsync reads it on its caller's thread.
    private int _abandonCount;

    internal DrillDownScanManager(
        Action<Action> uiThreadInvoke,
        Func<Action, Task> uiThreadInvokeAsync,
        Action<View> swapView,
        Action refreshStatusBarHints,
        Action<string> showError,
        Action restoreViewBeforeScan)
    {
        ArgumentNullException.ThrowIfNull(uiThreadInvoke);
        ArgumentNullException.ThrowIfNull(uiThreadInvokeAsync);
        ArgumentNullException.ThrowIfNull(swapView);
        ArgumentNullException.ThrowIfNull(refreshStatusBarHints);
        ArgumentNullException.ThrowIfNull(showError);
        ArgumentNullException.ThrowIfNull(restoreViewBeforeScan);

        _uiThreadInvoke = uiThreadInvoke;
        _uiThreadInvokeAsync = uiThreadInvokeAsync;
        _swapView = swapView;
        _refreshStatusBarHints = refreshStatusBarHints;
        _showError = showError;
        _restoreViewBeforeScan = restoreViewBeforeScan;
    }

    /// <summary>Gets a value indicating whether a scan is pending.</summary>
    internal bool IsScanRunning => _session is not null;

    /// <summary>
    /// Gets a value indicating whether the pending scan belongs to the current file session. A scan of a
    /// replaced file stays pending until it ends, but no longer describes what is on screen.
    /// </summary>
    internal bool IsScanRunningForCurrentFile => _session is { IsFileSessionReplaced: false };

    /// <summary>
    /// Shows the loading view, then runs <paramref name="scanAsync"/> and queues how it ended to the UI
    /// thread. Nothing runs, and no view or state changes, if this is disposed or the file session is
    /// replaced before the view is shown. The same holds if <see cref="Abandon"/> is called after this
    /// call but before the view is shown; an earlier <see cref="Abandon"/> does not affect this scan.
    /// A thrown scan shows its error here and is not rethrown, so no caller shows it again.
    /// A cancellation is rethrown unless <see cref="Cancel"/> or <see cref="Abandon"/> caused it.
    /// A result or failure of a scan whose file session was replaced meanwhile (another file was opened)
    /// is discarded without changing the new file's view or state; only the status bar hints are recomputed.
    /// A result or failure that is handled after this was disposed is ignored.
    /// </summary>
    /// <param name="scanAsync">
    /// Runs the scan with a token that <see cref="Cancel"/>, <see cref="Abandon"/> or replacing the
    /// file session cancels.
    /// </param>
    /// <param name="applyResult">Applies the scan's result on the UI thread.</param>
    /// <param name="fileSessionToken">The token of the file session the caller started the DrillDown for.</param>
    internal async ValueTask RunAsync(
        Func<CancellationToken, ValueTask<Result<DrillDownState>>> scanAsync,
        Action<Result<DrillDownState>> applyResult,
        CancellationToken fileSessionToken)
    {
        // Read before queuing, so an Abandon while Begin waits in the queue is noticed.
        int abandonCount = Volatile.Read(ref _abandonCount);
        DrillDownScanSession session = new(fileSessionToken);
        bool started = false;
        bool began = false;

        try
        {
            await _uiThreadInvokeAsync(() =>
            {
                started = true;
                began = Begin(session, abandonCount);
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!started)
        {
            // Begin never ran, so nothing else holds the session.
            session.Dispose();
            throw;
        }

        if (!began)
        {
            return;
        }

        if (await ScanAsync(scanAsync, session).ConfigureAwait(false) is not { } result)
        {
            return;
        }

        _uiThreadInvoke(() =>
        {
            End(session);

            // This can be disposed, the scan abandoned, or another file opened before this runs.
            if (_disposed || session.IsAbandoned)
            {
                return;
            }

            if (session.IsFileSessionReplaced)
            {
                RefreshHintsAfterDiscard();
                return;
            }

            applyResult(result);
        });
    }

    /// <summary>
    /// Cancels the pending scan at the user's request and restores the view it was started from.
    /// Does nothing when no scan is pending.
    /// </summary>
    internal void Cancel()
    {
        // Not Abandon: with no scan pending, a scan still waiting to begin must stay unaffected.
        if (AbandonPendingScan())
        {
            _restoreViewBeforeScan();
        }
    }

    /// <summary>
    /// Cancels the pending scan and leaves the screen to the caller: the scan's result or failure
    /// is never shown. A scan whose <see cref="RunAsync"/> was already called but whose loading view
    /// is not shown yet never starts. Returns <c>false</c> when no scan is pending, even if such a
    /// scan was stopped from starting.
    /// </summary>
    internal bool Abandon()
    {
        Interlocked.Increment(ref _abandonCount);
        return AbandonPendingScan();
    }

    private bool AbandonPendingScan()
    {
        if (_session is not { } session)
        {
            return false;
        }

        // Released first: canceling can resume the scan's continuation on this thread. The session
        // is disposed once the scan has actually ended.
        _session = null;
        session.Abandon();
        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _disposed = true;
        _session?.Dispose();
        _session = null;
    }

    // Returns false, with the session disposed, when the scan must not start.
    private bool Begin(DrillDownScanSession session, int abandonCountAtCall)
    {
        if (_disposed || session.IsFileSessionReplaced || abandonCountAtCall != _abandonCount)
        {
            session.Dispose();
            return false;
        }

        _session = session;

        try
        {
            _swapView(LoadingView.Create("Scanning…"));
            _refreshStatusBarHints();
        }
        catch
        {
            // No scan will start, so a session left pending would block the keys.
            End(session);
            throw;
        }

        return true;
    }

    // A newer pending session stays tracked when an older one ends.
    private void End(DrillDownScanSession session)
    {
        if (ReferenceEquals(_session, session))
        {
            _session = null;
        }

        session.Dispose();
    }

    // Returns null when there is no result to apply.
    private async ValueTask<Result<DrillDownState>?> ScanAsync(
        Func<CancellationToken, ValueTask<Result<DrillDownState>>> scanAsync,
        DrillDownScanSession session)
    {
        try
        {
            return await scanAsync(session.CancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _uiThreadInvoke(() => EndCanceled(session));
            if (session.IsAbandoned)
            {
                return null;
            }

            throw;
        }
        catch (Exception ex)
        {
            _uiThreadInvoke(() => EndFailed(session, ex));
            return null;
        }
    }

    private void EndCanceled(DrillDownScanSession session)
    {
        End(session);

        if (_disposed || session.IsAbandoned)
        {
            return;
        }

        // The display is left to whatever canceled the scan, but its view may have drawn the scan's hints.
        _refreshStatusBarHints();
    }

    // The display is left to the new file, but its view may have drawn the discarded scan's hints.
    private void RefreshHintsAfterDiscard()
    {
        if (_disposed)
        {
            return;
        }

        _refreshStatusBarHints();
    }

    // Ends the session first, so input is never left blocked if showing the error fails.
    private void EndFailed(DrillDownScanSession session, Exception exception)
    {
        End(session);

        if (_disposed || session.IsAbandoned)
        {
            return;
        }

        if (session.IsFileSessionReplaced)
        {
            RefreshHintsAfterDiscard();
            return;
        }

        _showError(string.IsNullOrEmpty(exception.Message)
            ? $"The DrillDown scan failed ({exception.GetType().Name})."
            : exception.Message);
        _refreshStatusBarHints();
    }
}

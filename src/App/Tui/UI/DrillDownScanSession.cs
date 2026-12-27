namespace Refedle.App.Tui.UI;

/// <summary>
/// One Full Aggregation DrillDown scan of one file session. The UI can abandon it alone, and
/// replacing the file session cancels it too. <see cref="CancellationToken"/> and
/// <see cref="IsAbandoned"/> may be read on any thread, also after disposal; every other
/// member is UI-thread exclusive.
/// </summary>
internal sealed class DrillDownScanSession : IDisposable
{
    private readonly CancellationTokenSource _abandonCts = new();
    private readonly CancellationTokenSource _scanCts;
    private readonly CancellationToken _abandonToken;
    private readonly CancellationToken _fileSessionToken;

    /// <summary>Creates a scan for the file session whose token is given.</summary>
    /// <param name="fileSessionToken">The token of the file session the scan is started for.</param>
    internal DrillDownScanSession(CancellationToken fileSessionToken)
    {
        _fileSessionToken = fileSessionToken;
        _abandonToken = _abandonCts.Token;
        _scanCts = CancellationTokenSource.CreateLinkedTokenSource(_abandonToken, fileSessionToken);
        CancellationToken = _scanCts.Token;
    }

    /// <summary>Gets the token canceled by <see cref="Abandon"/> or by replacing the file session.</summary>
    internal CancellationToken CancellationToken { get; }

    /// <summary>Gets whether the UI gave up on this scan, so its outcome must not be shown.</summary>
    internal bool IsAbandoned => _abandonToken.IsCancellationRequested;

    /// <summary>
    /// Gets whether the file session this scan was started for has been replaced, so its result
    /// belongs to a previous file.
    /// </summary>
    internal bool IsFileSessionReplaced => _fileSessionToken.IsCancellationRequested;

    /// <summary>Cancels the scan and marks it abandoned. Must not be called after disposal.</summary>
    internal void Abandon() => _abandonCts.Cancel();

    /// <inheritdoc/>
    public void Dispose()
    {
        // The linked source first: disposing it detaches it from the file session's token.
        _scanCts.Dispose();
        _abandonCts.Dispose();
    }
}

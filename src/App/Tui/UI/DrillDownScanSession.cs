namespace Refedle.App.Tui.UI;

/// <summary>
/// One Full Aggregation DrillDown scan of one file session. The user can cancel it alone, and
/// replacing the file session cancels it too. <see cref="CancellationToken"/> and
/// <see cref="IsCanceledByUser"/> may be read on any thread, also after disposal; every other
/// member is UI-thread exclusive.
/// </summary>
internal sealed class DrillDownScanSession : IDisposable
{
    private readonly CancellationTokenSource _userCts = new();
    private readonly CancellationTokenSource _scanCts;
    private readonly CancellationToken _userToken;
    private readonly CancellationToken _fileSessionToken;

    /// <summary>Creates a scan for the file session whose token is given.</summary>
    /// <param name="fileSessionToken">The token of the file session the scan is started for.</param>
    internal DrillDownScanSession(CancellationToken fileSessionToken)
    {
        _fileSessionToken = fileSessionToken;
        _userToken = _userCts.Token;
        _scanCts = CancellationTokenSource.CreateLinkedTokenSource(_userToken, fileSessionToken);
        CancellationToken = _scanCts.Token;
    }

    /// <summary>Gets the token canceled by <see cref="Cancel"/> or by replacing the file session.</summary>
    internal CancellationToken CancellationToken { get; }

    /// <summary>Gets whether the user canceled this scan.</summary>
    internal bool IsCanceledByUser => _userToken.IsCancellationRequested;

    /// <summary>
    /// Gets whether the file session this scan was started for has been replaced, so its result
    /// belongs to a previous file.
    /// </summary>
    internal bool IsFileSessionReplaced => _fileSessionToken.IsCancellationRequested;

    /// <summary>Cancels the scan at the user's request. Must not be called after disposal.</summary>
    internal void Cancel() => _userCts.Cancel();

    /// <inheritdoc/>
    public void Dispose()
    {
        // The linked source first: disposing it detaches it from the file session's token.
        _scanCts.Dispose();
        _userCts.Dispose();
    }
}

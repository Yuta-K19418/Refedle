namespace Refedle.App.Tui.UI;

/// <summary>
/// One Full Aggregation DrillDown scan, and the means for the user to cancel it alone.
/// <see cref="CancellationToken"/> and <see cref="IsCanceledByUser"/> may be read on any thread,
/// also after disposal; every other member is UI-thread exclusive.
/// </summary>
internal sealed class DrillDownScanSession : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private CancellationToken _fileSessionToken;

    internal DrillDownScanSession()
    {
        CancellationToken = _cts.Token;
    }

    /// <summary>Gets the token that is canceled only by <see cref="Cancel"/>.</summary>
    internal CancellationToken CancellationToken { get; }

    /// <summary>Gets whether the user canceled this scan.</summary>
    internal bool IsCanceledByUser => CancellationToken.IsCancellationRequested;

    /// <summary>
    /// Gets whether the file session this scan was bound to has been replaced, so its result
    /// belongs to a previous file. Never true before <see cref="BindFileSession"/>.
    /// </summary>
    internal bool IsFileSessionReplaced => _fileSessionToken.IsCancellationRequested;

    /// <summary>Binds this scan to the file session whose token is given, captured when the scan begins.</summary>
    /// <param name="fileSessionToken">The file session's token at the time the scan began.</param>
    internal void BindFileSession(CancellationToken fileSessionToken) => _fileSessionToken = fileSessionToken;

    /// <summary>Cancels the scan. Must not be called after disposal.</summary>
    internal void Cancel() => _cts.Cancel();

    /// <inheritdoc/>
    public void Dispose() => _cts.Dispose();
}

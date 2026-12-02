namespace Refedle.App.Tui.UI;

/// <summary>
/// One Full Aggregation DrillDown scan, and the means for the user to cancel it alone.
/// <see cref="CancellationToken"/> and <see cref="IsCanceledByUser"/> may be read on any thread,
/// also after disposal; every other member is UI-thread exclusive.
/// </summary>
internal sealed class DrillDownScanSession : IDisposable
{
    private readonly CancellationTokenSource _cts = new();

    internal DrillDownScanSession()
    {
        CancellationToken = _cts.Token;
    }

    /// <summary>Gets the token that is canceled only by <see cref="Cancel"/>.</summary>
    internal CancellationToken CancellationToken { get; }

    /// <summary>Gets whether the user canceled this scan.</summary>
    internal bool IsCanceledByUser => CancellationToken.IsCancellationRequested;

    /// <summary>Cancels the scan. Must not be called after disposal.</summary>
    internal void Cancel() => _cts.Cancel();

    /// <inheritdoc/>
    public void Dispose() => _cts.Dispose();
}

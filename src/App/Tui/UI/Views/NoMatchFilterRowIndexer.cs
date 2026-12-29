using Refedle.Engine.Filtering;

namespace Refedle.App.Tui.UI.Views;

/// <summary>
/// The <see cref="IFilterRowIndexer"/> of an action stack that filters on an absent column: no row
/// can match, so nothing is scanned.
/// </summary>
internal sealed class NoMatchFilterRowIndexer : IFilterRowIndexer
{
    // No scan position to report; observers see completion through the build task.
    public event Action<int, int>? ProgressChanged
    {
        add { }
        remove { }
    }

    /// <inheritdoc/>
    public int TotalMatchedRows => 0;

    /// <inheritdoc/>
    public int GetSourceRow(int filteredRow) => -1;

    /// <inheritdoc/>
    public Task BuildIndexAsync(CancellationToken ct) => Task.CompletedTask;
}

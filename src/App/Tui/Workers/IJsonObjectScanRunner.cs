using Refedle.Engine.IO.JsonObject;

namespace Refedle.App.Tui.Workers;

/// <summary>
/// Runs a JSON Object top-level scan on a background thread. Implemented on the worker side
/// so the UI layer never calls <c>Task.Run</c> directly.
/// </summary>
internal interface IJsonObjectScanRunner
{
    /// <summary>
    /// Runs the top-level scan of <paramref name="filePath"/> on a background thread.
    /// </summary>
    /// <param name="filePath">The file to scan.</param>
    /// <param name="ct">The cancellation token to observe.</param>
    /// <returns>The scanned top-level entries once the scan completes.</returns>
    Task<IReadOnlyList<JsonObjectEntry>> RunAsync(string filePath, CancellationToken ct);
}

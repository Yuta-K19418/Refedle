using Refedle.Engine.IO.JsonObject;

namespace Refedle.App.Tui.Workers;

/// <summary>
/// <see cref="IJsonObjectScanRunner"/> that runs <see cref="TopLevelScanner.Scan"/> on a <c>Task.Run</c> thread.
/// </summary>
internal sealed class JsonObjectScanRunner : IJsonObjectScanRunner
{
    /// <inheritdoc/>
    public Task<IReadOnlyList<JsonObjectEntry>> RunAsync(string filePath, CancellationToken ct)
    {
        return Task.Run(() => TopLevelScanner.Scan(filePath, ct), ct);
    }
}

namespace Refedle.App.Cli.IO;

internal interface IRecordReader : IDisposable
{
    ValueTask<bool> MoveNextAsync(CancellationToken ct);
    bool EvaluateFilters();

    /// <summary>
    /// Gets where in the input the current row comes from, as shown in warnings. The string is
    /// built on each read, so read it only when it is needed.
    /// </summary>
    string CurrentId { get; }

    /// <summary>
    /// Gets the cell data at the specified output column index for the current row.
    /// </summary>
    /// <remarks>
    /// The returned <see cref="CellData.Value"/> span is valid only until the next
    /// <see cref="GetCellData"/> call on this reader, and becomes invalid once this
    /// reader is disposed. Callers must consume the value before invoking this method
    /// again or disposing the reader.
    /// </remarks>
    CellData GetCellData(int outputColumnIndex);
}

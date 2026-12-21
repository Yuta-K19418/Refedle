namespace Refedle.App.Cli.IO;

/// <summary>
/// Batch-oriented record source for the DrillDown record readers. ReadNextBatch continues
/// where the previous call stopped, so the input is read once, front to end, with no
/// RowIndexer checkpoints. Implemented by thin structs so the generic
/// FullAggregationRecordReader&lt;TBatchSourceReader&gt; specializes without boxing.
/// </summary>
internal interface IBatchSourceReader : IDisposable
{
    /// <summary>
    /// Reads the next batch of raw record bytes, continuing where the previous call stopped.
    /// </summary>
    /// <param name="fetch">Maximum records to collect (non-negative).</param>
    /// <param name="ct">Cancels a read that is skipping unusable input; the batch is then lost.</param>
    /// <returns>Raw JSON bytes per record; empty once the source is exhausted.</returns>
    IReadOnlyList<JsonRawBytes> ReadNextBatch(int fetch, CancellationToken ct);
}

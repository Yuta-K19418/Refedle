namespace Refedle.App.Cli.IO;

/// <summary>
/// Batch-oriented row source for the DrillDown record readers. ReadNextBatch continues
/// where the previous call stopped, so the input is read once, front to end, with no
/// RowIndexer checkpoints. Implemented by thin structs so the generic
/// FullAggregationRecordReader&lt;TBatchSourceReader&gt; specializes without boxing.
/// </summary>
internal interface IBatchSourceReader : IDisposable
{
    /// <summary>Gets what a row number counts, as shown in warnings.</summary>
    string RowLabel { get; }

    /// <summary>
    /// Reads the next batch of raw row bytes, continuing where the previous call stopped.
    /// </summary>
    /// <param name="fetch">Maximum rows to collect (non-negative).</param>
    /// <param name="ct">Cancels a read that is skipping unusable input; the batch is then lost.</param>
    /// <returns>The rows with their positions; empty once the source is exhausted.</returns>
    NumberedRows ReadNextBatch(int fetch, CancellationToken ct);
}

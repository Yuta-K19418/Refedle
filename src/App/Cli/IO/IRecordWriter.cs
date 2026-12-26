namespace Refedle.App.Cli.IO;

// Synchronous disposal only: implementations are structs, and an async DisposeAsync would set its
// disposed flag on a copy. Await FlushAsync first: Dispose drops an unfinished record, and flushes
// the stream's remaining buffer by blocking the thread, without cancellation.
internal interface IRecordWriter : IDisposable
{
    ValueTask WriteHeaderAsync(CancellationToken ct);
    ValueTask WriteStartRecordAsync(CancellationToken ct);
    void WriteCellData(int outputColumnIndex, CellData cell);
    ValueTask WriteEndRecordAsync(CancellationToken ct);

    /// <summary>
    /// Called once after the record loop ends, before <see cref="FlushAsync"/> — the counterpart
    /// to <see cref="WriteHeaderAsync"/>. Writers with no closing frame implement it as a no-op.
    /// </summary>
    ValueTask WriteFooterAsync(CancellationToken ct);

    ValueTask FlushAsync(CancellationToken ct);
}

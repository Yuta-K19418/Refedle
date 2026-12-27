namespace Refedle.App.Cli.IO;

/// <summary>
/// Writes records to an output stream, which the writer owns and closes on disposal.
/// </summary>
/// <remarks>
/// <para>Output can pass through two buffers. The writer's own buffer holds the record being built,
/// and <see cref="WriteEndRecordAsync"/> hands the finished record to the stream. The stream may
/// hold some of those bytes in its own buffer before writing them to the destination, normally a
/// file; <see cref="FlushAsync"/> writes out whatever it still holds.</para>
/// <para>Before disposing, end the current record, then await <see cref="WriteFooterAsync"/> and
/// <see cref="FlushAsync"/>.</para>
/// <para><see cref="IDisposable.Dispose"/> discards a record that was not ended; flushing first does
/// not save it, because it never reached the stream. A file stream writes any bytes still in its
/// buffer synchronously as it closes, which can block the thread and cannot be cancelled.</para>
/// <para>Disposal is synchronous only because implementations are structs: an async DisposeAsync
/// would run on a copy, so the caller's writer would never be marked as disposed.</para>
/// </remarks>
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

// Roslyn resolves [assembly: SuppressMessage] Targets via fully-qualified documentation
// signatures, so parameter/event types are spelled out explicitly.
using System.Diagnostics.CodeAnalysis;

// DataFormat
[assembly: SuppressMessage(
    "Design",
    "MA0104:Do not create a type with a name from the BCL",
    Scope = "type",
    Target = "~T:Refedle.Engine.Types.DataFormat",
    Justification = "DataFormat is the established public domain type; renaming it would break the public API.")]

// TableRow
[assembly: SuppressMessage(
    "Design",
    "MA0104:Do not create a type with a name from the BCL",
    Scope = "type",
    Target = "~T:Refedle.Engine.IO.JsonLines.TableRow",
    Justification = "The clashing type is a WPF document element that this cross-platform TUI never references.")]

// DataRowReader
[assembly: SuppressMessage(
    "Design",
    "MA0045:Do not use blocking calls, even when the calling method must become async",
    Scope = "member",
    Target = "~M:Refedle.Engine.IO.Csv.DataRowReader.MoveNext(nietras.SeparatedValues.SepReader)",
    Justification = "The synchronous row-reading API would require asynchronous propagation through its callers.")]
[assembly: SuppressMessage(
    "Design",
    "MA0045:Do not use blocking calls, even when the calling method must become async",
    Scope = "member",
    Target = "~M:Refedle.Engine.IO.Csv.DataRowReader.SkipRows(nietras.SeparatedValues.SepReader,System.Int32)",
    Justification = "The synchronous row-reading API would require asynchronous propagation through its callers.")]
[assembly: SuppressMessage(
    "Design",
    "MA0045:Do not use blocking calls, even when the calling method must become async",
    Scope = "member",
    Target = "~M:Refedle.Engine.IO.Csv.DataRowReader.ReadRowsInto(nietras.SeparatedValues.SepReader,System.Int32,System.Collections.Generic.List{System.Collections.Generic.IReadOnlyList{System.ReadOnlyMemory{System.Char}}})",
    Justification = "The synchronous row-reading API would require asynchronous propagation through its callers.")]
[assembly: SuppressMessage(
    "Design",
    "MA0045:Do not use blocking calls, even when the calling method must become async",
    Scope = "member",
    Target = "~M:Refedle.Engine.IO.Csv.DataRowReader.EnumerateRowsCore(System.Int32)",
    Justification = "The synchronous row-reading API would require asynchronous propagation through its callers.")]

// KeyPathLeafCollector
[assembly: SuppressMessage(
    "Design",
    "MA0045:Do not use blocking calls, even when the calling method must become async",
    Scope = "member",
    Target = "~M:Refedle.Engine.IO.DrillDown.KeyPathLeafCollector.SynthesizeObject(System.ReadOnlySpan{System.Byte},System.ReadOnlySpan{System.Byte})",
    Justification = "The writer flushes only to an in-memory ArrayBufferWriter, so asynchronous flushing provides no I/O benefit.")]

// MmapService
[assembly: SuppressMessage(
    "Reliability",
    "CA2000:Dispose objects before losing scope",
    Scope = "member",
    Target = "~M:Refedle.Engine.IO.MmapService.Open(System.String,System.IO.FileAccess)",
    Justification = "MmapService ownership is transferred to the caller via Result<T>")]

// RowIndexerBase — Action-based events are an intentional design decision; see class remarks.
[assembly: SuppressMessage(
    "Design",
    "CA1003:Use generic event handler instances",
    Scope = "member",
    Target = "~E:Refedle.Engine.IO.RowIndexerBase.FirstCheckpointReached",
    Justification = "See class remarks for rationale")]
[assembly: SuppressMessage(
    "Design",
    "CA1003:Use generic event handler instances",
    Scope = "member",
    Target = "~E:Refedle.Engine.IO.RowIndexerBase.ProgressChanged",
    Justification = "See class remarks for rationale")]
[assembly: SuppressMessage(
    "Design",
    "CA1003:Use generic event handler instances",
    Scope = "member",
    Target = "~E:Refedle.Engine.IO.RowIndexerBase.BuildIndexCompleted",
    Justification = "See class remarks for rationale")]

// IRowIndexer
[assembly: SuppressMessage(
    "Design",
    "CA1003:Use generic event handler instances",
    Scope = "member",
    Target = "~E:Refedle.Engine.IO.IRowIndexer.FirstCheckpointReached",
    Justification = "See RowIndexerBase remarks for rationale")]
[assembly: SuppressMessage(
    "Design",
    "CA1003:Use generic event handler instances",
    Scope = "member",
    Target = "~E:Refedle.Engine.IO.IRowIndexer.ProgressChanged",
    Justification = "See RowIndexerBase remarks for rationale")]
[assembly: SuppressMessage(
    "Design",
    "CA1003:Use generic event handler instances",
    Scope = "member",
    Target = "~E:Refedle.Engine.IO.IRowIndexer.BuildIndexCompleted",
    Justification = "See RowIndexerBase remarks for rationale")]

// IFilterRowIndexer — Action-based progress event matches the IRowIndexer events above.
[assembly: SuppressMessage(
    "Design",
    "CA1003:Use generic event handler instances",
    Scope = "member",
    Target = "~E:Refedle.Engine.Filtering.IFilterRowIndexer.ProgressChanged",
    Justification = "See RowIndexerBase remarks for rationale")]
[assembly: SuppressMessage(
    "Design",
    "CA1003:Use generic event handler instances",
    Scope = "member",
    Target = "~E:Refedle.Engine.IO.Csv.FilterRowIndexer.ProgressChanged",
    Justification = "See RowIndexerBase remarks for rationale")]
[assembly: SuppressMessage(
    "Design",
    "CA1003:Use generic event handler instances",
    Scope = "member",
    Target = "~E:Refedle.Engine.IO.JsonLines.FilterRowIndexer.ProgressChanged",
    Justification = "See RowIndexerBase remarks for rationale")]

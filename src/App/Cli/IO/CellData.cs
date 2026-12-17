using Refedle.Engine.IO;

namespace Refedle.App.Cli.IO;

/// <summary>
///  A single CLI batch cell: its text plus the presence/encoding signals the
///  writer needs to emit it correctly. Passed between <see cref="IRecordReader"/>
///  and <see cref="IRecordWriter"/> in place of the former bare
///  <see cref="ReadOnlySpan{T}"/> of <see langword="char"/>.
/// </summary>
internal readonly ref struct CellData(
    ReadOnlySpan<char> value,
    CellPresence presence,
    CellEncoding encoding = CellEncoding.PlainText)
{
    public ReadOnlySpan<char> Value { get; } = value;

    public CellPresence Presence { get; } = presence;

    public CellEncoding Encoding { get; } = encoding;
}

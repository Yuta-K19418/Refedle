namespace Refedle.App.Cli.IO;

/// <summary>
///  How an <see cref="IRecordWriter"/> must serialize a <see cref="CellData"/>'s
///  <see cref="CellData.Value"/> — a purely syntactic decision, independent of the
///  cell's domain type (ColumnType is not involved anywhere in the batch path).
/// </summary>
internal enum CellEncoding
{
    PlainText,
    Raw,
    Numeric,
    Boolean,
}

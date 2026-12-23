namespace Refedle.App.Cli.IO;

/// <summary>Input rows read together. RowBytes[i] and RowNumbers[i] describe the same row.</summary>
/// <param name="RowBytes">The raw bytes of each row.</param>
/// <param name="RowNumbers">Each row's 1-based position in the input, as shown in warnings.</param>
internal readonly record struct NumberedRows(IReadOnlyList<JsonRawBytes> RowBytes, IReadOnlyList<long> RowNumbers);

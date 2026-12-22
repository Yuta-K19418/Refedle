namespace Refedle.App.Cli.IO;

/// <summary>A raw input row and its 1-based position in the input.</summary>
/// <param name="Number">The line number for JSON Lines, the element number for JSON Array.</param>
/// <param name="Bytes">The raw row bytes.</param>
internal readonly record struct NumberedRow(long Number, JsonRawBytes Bytes)
{
    /// <summary>Lazily numbers <paramref name="rows"/> from 1.</summary>
    /// <remarks>
    /// Counts in <see cref="long"/>: LINQ's indexed Select throws past <see cref="int.MaxValue"/> rows.
    /// </remarks>
    public static IEnumerable<NumberedRow> Enumerate(IEnumerable<JsonRawBytes> rows)
    {
        long number = 0;
        foreach (JsonRawBytes bytes in rows)
        {
            number++;
            yield return new NumberedRow(number, bytes);
        }
    }
}

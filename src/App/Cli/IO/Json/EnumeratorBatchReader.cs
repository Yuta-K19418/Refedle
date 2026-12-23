namespace Refedle.App.Cli.IO.Json;

/// <summary>
/// Collects up to a requested number of rows from a forward-only enumerator, so the batch
/// sources share one continue-where-you-left-off implementation.
/// </summary>
internal static class EnumeratorBatchReader
{
    public static NumberedRows ReadNext(IEnumerator<NumberedRow> rows, int fetch)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fetch);

        List<JsonRawBytes> batch = [];
        batch.EnsureCapacity(fetch);
        List<long> numbers = [];
        numbers.EnsureCapacity(fetch);
        while (batch.Count < fetch && rows.MoveNext())
        {
            batch.Add(rows.Current.Bytes);
            numbers.Add(rows.Current.Number);
        }

        return new NumberedRows(batch, numbers);
    }
}

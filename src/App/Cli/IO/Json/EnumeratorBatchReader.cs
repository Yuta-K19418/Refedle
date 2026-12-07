namespace Refedle.App.Cli.IO.Json;

/// <summary>
/// Collects up to a requested number of records from a forward-only enumerator, so the batch
/// sources share one continue-where-you-left-off implementation.
/// </summary>
internal static class EnumeratorBatchReader
{
    public static IReadOnlyList<JsonRawBytes> ReadNext(IEnumerator<JsonRawBytes> records, int fetch)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fetch);

        List<JsonRawBytes> batch = [];
        batch.EnsureCapacity(fetch);
        while (batch.Count < fetch && records.MoveNext())
        {
            batch.Add(records.Current);
        }

        return batch;
    }
}

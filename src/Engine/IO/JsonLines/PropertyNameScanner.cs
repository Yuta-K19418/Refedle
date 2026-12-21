using System.Diagnostics;
using System.Text.Json;

namespace Refedle.Engine.IO.JsonLines;

/// <summary>
/// Collects JSON object property names across JSON Lines rows, in first-appearance order,
/// without inferring value types.
/// </summary>
public static class PropertyNameScanner
{
    /// <summary>
    /// Scans raw lines, adding any newly-seen property names to
    /// <paramref name="seen"/>/<paramref name="order"/>. The sequence is consumed lazily, so a
    /// caller can pass a forward-only line enumeration of a whole file; the same pair of
    /// accumulator collections can also be shared and grown across repeated calls rather than
    /// each call allocating and returning its own list.
    /// </summary>
    public static void ScanPropertyNames(IEnumerable<JsonRawBytes> rawLines, ISet<string> seen, IList<string> order)
    {
        ArgumentNullException.ThrowIfNull(rawLines);
        ArgumentNullException.ThrowIfNull(seen);
        ArgumentNullException.ThrowIfNull(order);

        foreach (JsonRawBytes line in rawLines)
        {
            ScanLine(line.Span, seen, order);
        }
    }

    private static void ScanLine(ReadOnlySpan<byte> line, ISet<string> seen, IList<string> order)
    {
        if (!JsonLineValidator.IsSingleJsonObject(line))
        {
            return;
        }

        Utf8JsonReader reader = new(line);
        reader.Read(); // The check above guarantees the opening brace.

        // ScanProperty consumes each value whole, so only property names reach this loop.
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            ScanProperty(ref reader, seen, order);
        }
    }

    // Reads one "key": value pair (reader positioned at PropertyName); nested object/array
    // values are skipped whole.
    private static void ScanProperty(ref Utf8JsonReader reader, ISet<string> seen, IList<string> order)
    {
        string propertyName = reader.GetString() ?? throw new UnreachableException("GetString() returned null on a PropertyName token.");
        if (seen.Add(propertyName))
        {
            order.Add(propertyName);
        }

        reader.Read();
        reader.Skip();
    }
}

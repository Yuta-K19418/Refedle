using Refedle.Engine.IO.JsonLines;

namespace Refedle.Engine.IO.DrillDown;

/// <summary>
/// Filters out the JSON Lines records that Full Aggregation DrillDown cannot use.
/// </summary>
public static class InvalidLineFilter
{
    /// <summary>
    /// Lazily yields each line from <paramref name="lines"/> that holds exactly one well-formed
    /// JSON value of any kind; blank and malformed lines are dropped.
    /// <paramref name="ct"/> is observed for every source line, dropped ones included, and once
    /// more at the end of the source, so a long malformed run cannot outlast a cancellation.
    /// </summary>
    public static IEnumerable<JsonRawBytes> SkipInvalidLines(
        IEnumerable<JsonRawBytes> lines,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lines);

        return SkipInvalidLinesCore(lines, ct);
    }

    private static IEnumerable<JsonRawBytes> SkipInvalidLinesCore(
        IEnumerable<JsonRawBytes> lines,
        CancellationToken ct)
    {
        foreach (JsonRawBytes line in lines)
        {
            ct.ThrowIfCancellationRequested();

            if (JsonLineValidator.IsSingleJsonValue(line.Span))
            {
                yield return line;
            }
        }

        ct.ThrowIfCancellationRequested();
    }
}

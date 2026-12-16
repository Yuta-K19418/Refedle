using Refedle.Engine.Utilities;

namespace Refedle.Engine.IO.DrillDown;

/// <summary>
/// Filters out empty and whitespace-only JSON Lines records for Full Aggregation DrillDown.
/// </summary>
public static class BlankLineFilter
{
    /// <summary>
    /// Lazily yields each line from <paramref name="lines"/> that is neither empty nor made up
    /// only of ASCII whitespace (space, tab, CR, or LF).
    /// </summary>
    public static IEnumerable<JsonRawBytes> SkipBlankLines(IEnumerable<JsonRawBytes> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        return SkipBlankLinesCore(lines);
    }

    private static IEnumerable<JsonRawBytes> SkipBlankLinesCore(IEnumerable<JsonRawBytes> lines)
    {
        foreach (JsonRawBytes line in lines)
        {
            if (!StringUtility.IsWhiteSpace(line.Span))
            {
                yield return line;
            }
        }
    }
}

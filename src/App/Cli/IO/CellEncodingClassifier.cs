using Refedle.Engine.IO;

namespace Refedle.App.Cli.IO;

/// <summary>
///  Shared text-to-<see cref="CellEncoding"/> heuristic used by CSV reads and by
///  transformed-column output. Detection order is bool → long → double → text;
///  numeric detection is shared via <see cref="NumericParser"/>.
/// </summary>
internal static class CellEncodingClassifier
{
    /// <summary>
    ///  Classifies plain cell text into the encoding the JSON Lines writer needs.
    /// </summary>
    public static CellEncoding Classify(ReadOnlySpan<char> value)
    {
        if (bool.TryParse(value, out _))
        {
            return CellEncoding.Boolean;
        }

        if (NumericParser.IsNumeric(value))
        {
            return CellEncoding.Numeric;
        }

        return CellEncoding.PlainText;
    }
}

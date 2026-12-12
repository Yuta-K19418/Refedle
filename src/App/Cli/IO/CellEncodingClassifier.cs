using Refedle.Engine.IO;

namespace Refedle.App.Cli.IO;

/// <summary>
///  Shared text-to-<see cref="CellEncoding"/> heuristic used by CSV reads and by
///  transformed-column output. Detection order is bool → long → finite double → text;
///  numeric detection is shared via <see cref="NumericParser"/>. NaN, Infinity and
///  out-of-range values are classified as text because JSON cannot represent them as numbers.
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

        return IsFiniteNumeric(value) ? CellEncoding.Numeric : CellEncoding.PlainText;
    }

    // JSON has no literal for NaN/Infinity, and NumericParser accepts them (and out-of-range
    // values such as 1e400), so they must be written as text instead of a JSON number.
    private static bool IsFiniteNumeric(ReadOnlySpan<char> value) =>
        NumericParser.TryParseWholeNumber(value, out _)
        || (NumericParser.TryParseFloatingPoint(value, out double number) && double.IsFinite(number));
}

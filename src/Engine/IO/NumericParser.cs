using System.Buffers.Text;
using System.Globalization;

namespace Refedle.Engine.IO;

/// <summary>
/// Single place that decides what counts as a number across type inference, filtering,
/// CLI output and display.
/// </summary>
/// <remarks>
/// The <see cref="char"/> overloads use <see cref="NumberStyles.Integer"/> for whole numbers and
/// <see cref="NumberStyles.Float"/> | <see cref="NumberStyles.AllowThousands"/> for floating point,
/// both with <see cref="CultureInfo.InvariantCulture"/>. Surrounding ASCII spaces are accepted;
/// other whitespace (e.g. full-width space, NBSP) is not. Only the floating point overload
/// accepts thousands separators.
/// The <see cref="byte"/> overloads use <see cref="Utf8Parser"/> and require every byte to be
/// consumed, so surrounding whitespace and thousands separators are rejected.
/// </remarks>
public static class NumericParser
{
    private const NumberStyles FloatingPointStyles = NumberStyles.Float | NumberStyles.AllowThousands;

    /// <summary>
    /// Tries to parse chars as a whole number (int64).
    /// </summary>
    public static bool TryParseWholeNumber(ReadOnlySpan<char> value, out long result) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result);

    /// <summary>
    /// Tries to parse UTF-8 bytes as a whole number (int64), requiring the whole span to be consumed.
    /// </summary>
    public static bool TryParseWholeNumber(ReadOnlySpan<byte> value, out long result) =>
        Utf8Parser.TryParse(value, out result, out int bytesConsumed)
        && bytesConsumed == value.Length;

    /// <summary>
    /// Tries to parse chars as a floating point number (double). Accepts whole numbers,
    /// thousands separators, exponents, and NaN/Infinity.
    /// </summary>
    public static bool TryParseFloatingPoint(ReadOnlySpan<char> value, out double result) =>
        double.TryParse(value, FloatingPointStyles, CultureInfo.InvariantCulture, out result);

    /// <summary>
    /// Tries to parse UTF-8 bytes as a floating point number (double), requiring the whole
    /// span to be consumed. Accepts exponents; values beyond double range become Infinity
    /// and still succeed, matching the char overload.
    /// </summary>
    public static bool TryParseFloatingPoint(ReadOnlySpan<byte> value, out double result) =>
        Utf8Parser.TryParse(value, out result, out int bytesConsumed)
        && bytesConsumed == value.Length;

    /// <summary>
    /// Returns true when chars parse as either a whole number or a floating point number.
    /// </summary>
    public static bool IsNumeric(ReadOnlySpan<char> value) =>
        TryParseWholeNumber(value, out _) || TryParseFloatingPoint(value, out _);
}

using System.Globalization;

namespace Refedle.Engine.IO;

/// <summary>
/// Single place that decides what counts as a timestamp across type inference, filtering,
/// CLI output and display.
/// </summary>
/// <remarks>
/// Parsing uses <see cref="CultureInfo.InvariantCulture"/> and <see cref="DateTimeStyles.AssumeUniversal"/>,
/// so input without an offset is treated as UTC and the result never depends on the machine's time zone.
/// The clock time and offset are kept as written. <see cref="DateTimeStyles.AdjustToUniversal"/> is
/// deliberately not used because it would rewrite the written clock time to UTC.
/// </remarks>
public static class TimestampParser
{
    /// <summary>
    /// Tries to parse chars as a timestamp. Input without an offset is treated as UTC.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<char> value, out DateTimeOffset result) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out result);
}

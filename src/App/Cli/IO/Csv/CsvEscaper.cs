using System.Buffers;
using System.Text;

namespace Refedle.App.Cli.IO.Csv;

internal static class CsvEscaper
{
    /// <summary>Writes <paramref name="value"/> to <paramref name="output"/> as one UTF-8 CSV field.</summary>
    internal static void WriteCsvValue(ReadOnlySpan<char> value, IBufferWriter<byte> output)
    {
        bool needsQuoting =
            value.IsEmpty
            || value.Contains('"')
            || value.Contains(',')
            || value.Contains('\n')
            || value.Contains('\r');

        if (!needsQuoting)
        {
            Encoding.UTF8.GetBytes(value, output);
            return;
        }

        output.Write("\""u8);
        ReadOnlySpan<char> remaining = value;
        int quoteIndex = remaining.IndexOf('"');
        while (quoteIndex >= 0)
        {
            // Write through the quote, then repeat it.
            Encoding.UTF8.GetBytes(remaining[..(quoteIndex + 1)], output);
            output.Write("\""u8);
            remaining = remaining[(quoteIndex + 1)..];
            quoteIndex = remaining.IndexOf('"');
        }

        Encoding.UTF8.GetBytes(remaining, output);
        output.Write("\""u8);
    }
}

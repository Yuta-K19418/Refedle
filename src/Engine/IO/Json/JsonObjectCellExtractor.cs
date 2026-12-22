using System.Text;
using System.Text.Json;
using Refedle.Engine.Utilities;

namespace Refedle.Engine.IO.Json;

/// <summary>
/// Extracts cell values from a raw JSON Object value by property (column) name.
/// Uses Utf8JsonReader for zero-allocation scanning of top-level properties.
/// Shared by JSON Lines table sources and the DrillDown FocusedTable source.
/// </summary>
public static class JsonObjectCellExtractor
{
    /// <summary>
    /// Cell value returned for malformed JSON.
    /// </summary>
    public const string ErrorValue = "<error>";

    /// <summary>
    /// Cell value returned for missing keys or JSON null.
    /// </summary>
    public const string NullValue = "<null>";

    /// <summary>
    /// Extracts a cell value from a raw JSON line by column name.
    /// </summary>
    /// <param name="lineBytes">Raw bytes of a single JSON Lines row.</param>
    /// <param name="columnNameUtf8">Pre-encoded UTF-8 bytes of the target column name.</param>
    /// <returns>
    /// The cell's <see cref="CellPresence"/> and its display text.
    /// JSON null yields (<see cref="CellPresence.Null"/>, "&lt;null&gt;"), a missing key
    /// (<see cref="CellPresence.Missing"/>, "&lt;null&gt;"), and malformed JSON
    /// (<see cref="CellPresence.Invalid"/>, "&lt;error&gt;"). Any other value is
    /// <see cref="CellPresence.Value"/> with its text, even when that text is "&lt;null&gt;".
    /// </returns>
    public static (CellPresence presence, string text) ExtractCell(ReadOnlySpan<byte> lineBytes, ReadOnlySpan<byte> columnNameUtf8)
    {
        if (lineBytes.IsEmpty)
        {
            return (CellPresence.Invalid, ErrorValue);
        }

        try
        {
            Utf8JsonReader reader = new(lineBytes);

            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return (CellPresence.Invalid, ErrorValue);
            }

            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject)
                {
                    break;
                }

                if (reader.TokenType != JsonTokenType.PropertyName)
                {
                    continue;
                }

                if (!reader.ValueTextEquals(columnNameUtf8))
                {
                    reader.Skip();
                    continue;
                }

                if (!reader.Read())
                {
                    return (CellPresence.Invalid, ErrorValue);
                }

                return FormatValue(ref reader);
            }

            return (CellPresence.Missing, NullValue);
        }
        catch (JsonException)
        {
            return (CellPresence.Invalid, ErrorValue);
        }
    }

    /// <summary>
    /// Formats the display text of a value already sliced out of its containing object.
    /// </summary>
    /// <param name="valueBytes">The raw bytes of exactly one well-formed JSON value.</param>
    /// <returns>The same presence and text <see cref="ExtractCell"/> yields for that value.</returns>
    public static (CellPresence presence, string text) ExtractValue(ReadOnlySpan<byte> valueBytes)
    {
        Utf8JsonReader reader = new(valueBytes);
        reader.Read();
        return FormatValue(ref reader);
    }

    private static (CellPresence presence, string text) FormatValue(ref Utf8JsonReader reader)
    {
        // Numbers return the raw token text (e.g. "1.50", "1e3") so the original
        // notation is preserved; cast columns are reformatted by CellDisplayFormatter.
        return reader.TokenType switch
        {
            JsonTokenType.Number => (CellPresence.Value, Encoding.UTF8.GetString(reader.ValueSpan)),
            JsonTokenType.String => (CellPresence.Value, StringUtility.DecodeJsonString(ref reader)),
            JsonTokenType.True => (CellPresence.Value, "True"),
            JsonTokenType.False => (CellPresence.Value, "False"),
            JsonTokenType.Null => (CellPresence.Null, NullValue),
            JsonTokenType.StartObject => (CellPresence.Value, JsonByteExtractor.FormatObjectPreview(ref reader)),
            JsonTokenType.StartArray => (CellPresence.Value, JsonByteExtractor.FormatArrayPreview(ref reader)),
            _ => (CellPresence.Invalid, ErrorValue),
        };
    }
}

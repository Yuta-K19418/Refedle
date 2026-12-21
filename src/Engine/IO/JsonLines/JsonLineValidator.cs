using System.Text.Json;
using System.Text.Unicode;
using Refedle.Engine.Utilities;

namespace Refedle.Engine.IO.JsonLines;

/// <summary>
/// Validates JSON Lines rows as whole lines: a row must hold exactly one well-formed JSON value
/// with nothing but whitespace after it. The whole line is read because cell reads stop at their
/// column and would miss later damage.
/// </summary>
public static class JsonLineValidator
{
    /// <summary>
    /// Returns whether the line holds exactly one well-formed JSON object.
    /// Only whitespace may follow the closing brace.
    /// </summary>
    public static bool IsSingleJsonObject(ReadOnlySpan<byte> line) =>
        IsSingleValueOfKind(line, JsonTokenType.StartObject);

    /// <summary>
    /// Returns whether the line holds exactly one well-formed JSON value of any kind
    /// (object, array, string, number, boolean, or null). Only whitespace may follow the value.
    /// </summary>
    public static bool IsSingleJsonValue(ReadOnlySpan<byte> line) =>
        IsSingleValueOfKind(line, null);

    // Utf8JsonReader reports malformed input only by throwing, hence the catch.
    private static bool IsSingleValueOfKind(ReadOnlySpan<byte> line, JsonTokenType? requiredFirstToken)
    {
        // A blank line holds no value; rejecting it here spares the reader's exception.
        if (StringUtility.IsWhiteSpace(line))
        {
            return false;
        }

        // Utf8JsonReader does not validate the UTF-8 inside strings it only skips over.
        if (!Utf8.IsValid(line))
        {
            return false;
        }

        try
        {
            Utf8JsonReader reader = new(line);
            if (!reader.Read() || (requiredFirstToken is { } required && reader.TokenType != required))
            {
                return false;
            }

            reader.Skip();

            // Only whitespace may follow the value; Read() throws on anything else.
            return !reader.Read();
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

namespace Refedle.Engine.IO.Json;

/// <summary>
///  Whether a cell carries a usable value and, when it does not, why
///  (explicit null, an absent property, or an unreadable source). Lets callers
///  tell a real "&lt;null&gt;"/"&lt;error&gt;" string apart from a missing value
///  without comparing display text.
/// </summary>
public enum CellPresence
{
    /// <summary>The cell holds a usable value.</summary>
    Value,
    /// <summary>The property is present with an explicit JSON null.</summary>
    Null,
    /// <summary>The property is absent from the row.</summary>
    Missing,
    /// <summary>The row is unreadable or not a JSON object.</summary>
    Invalid,
}

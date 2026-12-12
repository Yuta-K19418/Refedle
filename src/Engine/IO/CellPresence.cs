namespace Refedle.Engine.IO;

/// <summary>
///  Whether a cell carries a usable value and, when it does not, why
///  (explicit null, an absent field, or an unreadable source). Lets callers
///  tell a real "&lt;null&gt;"/"&lt;error&gt;" string apart from a missing value
///  without comparing display text.
/// </summary>
public enum CellPresence
{
    /// <summary>The cell holds a usable value.</summary>
    Value,
    /// <summary>The cell is present with an explicit null.</summary>
    Null,
    /// <summary>The field is absent from the row.</summary>
    Missing,
    /// <summary>The source is unreadable, so no value can be taken from it.</summary>
    Invalid,
}

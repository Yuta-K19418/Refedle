namespace Refedle.Engine.IO.JsonLines;

/// <summary>
/// One cached JSON Lines table row.
/// </summary>
/// <param name="IsValid">Whether the line holds exactly one well-formed JSON object.</param>
/// <param name="Bytes">Raw bytes of the line.</param>
public readonly record struct TableRow(bool IsValid, JsonRawBytes Bytes);

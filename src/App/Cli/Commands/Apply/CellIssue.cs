namespace Refedle.App.Cli.Commands.Apply;

/// <summary>
/// One source cell that could not be processed as the recipe specified: a timestamp
/// transform whose value failed to parse, or a source cell that was unreadable. The cell
/// itself is still written to the output.
/// </summary>
/// <param name="Id">The record the cell belongs to.</param>
/// <param name="ColumnName">The source column name in the input file.</param>
/// <param name="RawValue">The raw cell text captured at read time; empty when the source value was unreadable.</param>
/// <param name="Reason">Why the cell could not be processed.</param>
internal sealed record CellIssue(string Id, string ColumnName, string RawValue, string Reason)
    : Issue(Id, Reason);

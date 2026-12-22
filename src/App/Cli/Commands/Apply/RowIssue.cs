namespace Refedle.App.Cli.Commands.Apply;

/// <summary>
/// One input row that was skipped and therefore is absent from the output.
/// </summary>
/// <param name="Id">The skipped row.</param>
/// <param name="Reason">Why the row was skipped.</param>
internal sealed record RowIssue(string Id, string Reason) : Issue(Id, Reason)
{
    public const string BlankOrInvalidJsonReason = "skipped because it is blank or not valid JSON";
    public const string NotJsonObjectReason = "skipped because it is not a JSON object";
}

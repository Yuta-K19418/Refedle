namespace Refedle.App.Cli.Commands.Apply;

/// <summary>
/// Something in the input that one run could not process as specified. Issues are data-quality
/// signals reported as warnings; they change the exit code only with <c>--strict</c>.
/// </summary>
/// <param name="Id">Where in the input it happened, as shown to the user (e.g. <c>Line 11</c>).</param>
/// <param name="Reason">Why it could not be processed.</param>
internal closed record Issue(string Id, string Reason)
{
    /// <summary>
    /// Maximum number of detailed entries collected and reported per run, counted separately
    /// for each kind of issue, so a wrong-column recipe cannot flood the output with one
    /// warning per row. Shared by the collection and reporting points.
    /// </summary>
    public const int MaxReportedIssues = 100;
}

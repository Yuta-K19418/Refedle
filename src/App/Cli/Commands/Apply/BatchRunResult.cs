namespace Refedle.App.Cli.Commands.Apply;

/// <summary>
/// The outcome of one batch run: the exit code plus the issues collected while processing,
/// capped at <see cref="Issue.MaxReportedIssues"/> detailed entries of each kind.
/// </summary>
/// <param name="ExitCode">The exit code of the batch run.</param>
/// <param name="Issues">The collected issues.</param>
/// <param name="HasMoreCellIssues">Whether more cell issues existed than were kept in <paramref name="Issues"/>.</param>
/// <param name="SkippedRowCount">The number of skipped rows, including those not kept in <paramref name="Issues"/>.</param>
internal sealed record BatchRunResult(
    ExitCode ExitCode,
    IReadOnlyList<Issue> Issues,
    bool HasMoreCellIssues,
    long SkippedRowCount);

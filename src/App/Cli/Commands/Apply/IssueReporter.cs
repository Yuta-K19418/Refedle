using System.Globalization;

namespace Refedle.App.Cli.Commands.Apply;

/// <summary>
/// Renders the issues collected during a successful batch run as end-of-run warnings.
/// Reported once after the run, not per row, so the worst case (a wrong-column recipe where
/// every row fails) stays bounded by <see cref="Issue.MaxReportedIssues"/> entries per kind.
/// </summary>
internal static class IssueReporter
{
    /// <summary>
    /// Writes the skipped rows, then the cell issues, each introduced by a header line.
    /// The skipped rows are closed by their total count; the cell issues by a "more than N"
    /// indicator when their list was capped. A kind with no issues writes nothing.
    /// </summary>
    /// <param name="issues">The collected issues.</param>
    /// <param name="hasMoreCellIssues">Whether more cell issues existed than were collected.</param>
    /// <param name="skippedRowCount">The number of skipped rows, listed or not.</param>
    /// <param name="logger">The app logger to write the warnings to.</param>
    public static async ValueTask ReportAsync(
        IReadOnlyList<Issue> issues,
        bool hasMoreCellIssues,
        long skippedRowCount,
        IAppLogger logger)
    {
        await ReportRowIssuesAsync(issues, skippedRowCount, logger).ConfigureAwait(false);
        await ReportCellIssuesAsync(issues, hasMoreCellIssues, logger).ConfigureAwait(false);
    }

    private static async ValueTask ReportRowIssuesAsync(
        IReadOnlyList<Issue> issues,
        long skippedRowCount,
        IAppLogger logger)
    {
        if (skippedRowCount == 0)
        {
            return;
        }

        await logger.WriteWarningAsync("Some JSON Lines rows were skipped:").ConfigureAwait(false);

        foreach (RowIssue issue in issues.OfType<RowIssue>())
        {
            await logger.WriteWarningAsync($"{issue.Id}: {issue.Reason}").ConfigureAwait(false);
        }

        await logger.WriteWarningAsync(FormatSkippedTotal(skippedRowCount)).ConfigureAwait(false);
    }

    private static string FormatSkippedTotal(long skippedRowCount)
    {
        string count = skippedRowCount.ToString(CultureInfo.InvariantCulture);
        string noun = skippedRowCount == 1 ? "row" : "rows";
        return skippedRowCount > Issue.MaxReportedIssues
            ? $"Skipped {count} {noun} in total; only the first {Issue.MaxReportedIssues} are listed."
            : $"Skipped {count} {noun} in total.";
    }

    private static async ValueTask ReportCellIssuesAsync(
        IReadOnlyList<Issue> issues,
        bool hasMoreCellIssues,
        IAppLogger logger)
    {
        CellIssue[] cellIssues = [.. issues.OfType<CellIssue>()];
        if (cellIssues.Length == 0)
        {
            return;
        }

        await logger.WriteWarningAsync("Some source cells could not be processed as specified:").ConfigureAwait(false);

        foreach (CellIssue issue in cellIssues)
        {
            await logger.WriteWarningAsync(FormatCellEntry(issue)).ConfigureAwait(false);
        }

        if (hasMoreCellIssues)
        {
            await logger.WriteWarningAsync(
                $"More than {Issue.MaxReportedIssues} source cells could not be processed; only the first {Issue.MaxReportedIssues} are listed.").ConfigureAwait(false);
        }
    }

    // Unreadable source cells have no text to show, so the raw value is omitted there.
    private static string FormatCellEntry(CellIssue issue) =>
        issue.RawValue.Length == 0
            ? $"{issue.Id}, column \"{issue.ColumnName}\": {issue.Reason}"
            : $"{issue.Id}, column \"{issue.ColumnName}\": {issue.Reason} (\"{issue.RawValue}\")";
}

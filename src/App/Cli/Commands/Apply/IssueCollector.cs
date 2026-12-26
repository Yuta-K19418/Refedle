using System.Globalization;

namespace Refedle.App.Cli.Commands.Apply;

/// <summary>
/// Accumulates the issues of one run, keeping at most <see cref="Issue.MaxReportedIssues"/>
/// detailed entries of each kind (accumulation across loop iterations). It is a class so that
/// the record readers, which are structs, record into the same instance from any copy.
/// </summary>
/// <param name="isStrict">Whether the run fails on its first issue (<c>--strict</c>).</param>
internal sealed class IssueCollector(bool isStrict = false)
{
    private readonly List<Issue> _issues = [];
    private int _listedCellIssueCount;

    public IReadOnlyList<Issue> Issues => _issues;

    public bool HasMoreCellIssues { get; private set; }

    /// <summary>Gets the number of skipped rows, including the ones beyond the listed entries.</summary>
    public long SkippedRowCount { get; private set; }

    /// <summary>Gets a value indicating whether a strict run has an issue and must stop.</summary>
    public bool ShouldStop => isStrict && _issues.Count > 0;

    /// <summary>
    /// Returns whether another cell issue can be listed, and otherwise remembers that there were
    /// more. Callers ask before building the issue, so that once capped, a failing cell costs no
    /// allocation.
    /// </summary>
    public bool TryReserveCellIssue()
    {
        if (_listedCellIssueCount < Issue.MaxReportedIssues)
        {
            return true;
        }

        HasMoreCellIssues = true;
        return false;
    }

    /// <summary>Lists a cell issue that <see cref="TryReserveCellIssue"/> made room for.</summary>
    public void AddCellIssue(CellIssue issue)
    {
        _issues.Add(issue);
        _listedCellIssueCount++;
    }

    /// <summary>Counts one skipped line of the input file, and lists it while there is room.</summary>
    /// <param name="lineNumber">1-based line number in the input file.</param>
    /// <param name="reason">Why the line was skipped.</param>
    public void AddSkippedLine(long lineNumber, string reason)
    {
        SkippedRowCount++;
        if (SkippedRowCount > Issue.MaxReportedIssues)
        {
            return;
        }

        _issues.Add(new RowIssue(string.Create(CultureInfo.InvariantCulture, $"Line {lineNumber}"), reason));
    }
}

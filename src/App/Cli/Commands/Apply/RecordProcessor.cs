using Refedle.App.Cli.IO;
using Refedle.Engine;

namespace Refedle.App.Cli.Commands.Apply;

internal static class RecordProcessor
{
    public static async ValueTask<BatchRunResult> ProcessAsync<TReader, TWriter>(
        TReader reader,
        TWriter writer,
        IReadOnlyList<BatchOutputColumn> columns,
        IssueCollector collector,
        CancellationToken ct)
        where TReader : struct, IRecordReader
        where TWriter : struct, IRecordWriter
    {
        await writer.WriteHeaderAsync(ct).ConfigureAwait(false);

        while (await reader.MoveNextAsync(ct).ConfigureAwait(false))
        {
            ct.ThrowIfCancellationRequested();

            // Skipped lines are recorded inside MoveNextAsync, ahead of the row it returned. Drill-down
            // readers read ahead in batches, so one may be reported before an earlier row's cell issue (accepted).
            if (collector.ShouldStop)
            {
                return CreateResult(ExitCode.Failure, collector);
            }

            if (!reader.EvaluateFilters())
            {
                continue;
            }

            await writer.WriteStartRecordAsync(ct).ConfigureAwait(false);

            for (int i = 0; i < columns.Count; i++)
            {
                BatchOutputColumn column = columns[i];
                CellData cell = reader.GetCellData(i);
                ResolvedCellData resolvedCell = CellResolver.ResolveCell(column.Transform, cell);
                AddIssueIfAny(collector, in reader, column.SourceName, resolvedCell);
                writer.WriteCellData(i, resolvedCell.Cell);
            }

            await writer.WriteEndRecordAsync(ct).ConfigureAwait(false);

            if (collector.ShouldStop)
            {
                return CreateResult(ExitCode.Failure, collector);
            }
        }

        // Lines skipped after the last row are only known once MoveNextAsync has returned false.
        if (collector.ShouldStop)
        {
            return CreateResult(ExitCode.Failure, collector);
        }

        await writer.WriteFooterAsync(ct).ConfigureAwait(false);
        await writer.FlushAsync(ct).ConfigureAwait(false);
        return CreateResult(ExitCode.Success, collector);
    }

    private static BatchRunResult CreateResult(ExitCode exitCode, IssueCollector collector) =>
        new(exitCode, collector.Issues, collector.HasMoreCellIssues, collector.SkippedRowCount);

    // Takes the reader, not its CurrentId, because the ID string is built on each read.
    private static void AddIssueIfAny<TReader>(
        IssueCollector collector, in TReader reader, string sourceName, ResolvedCellData resolvedCell)
        where TReader : struct, IRecordReader
    {
        if (!resolvedCell.HasIssue || !collector.TryReserveCellIssue())
        {
            return;
        }

        collector.AddCellIssue(new CellIssue(
            reader.CurrentId, sourceName, resolvedCell.Cell.Value.ToString(), resolvedCell.Reason));
    }
}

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
        }

        await writer.WriteFooterAsync(ct).ConfigureAwait(false);
        await writer.FlushAsync(ct).ConfigureAwait(false);
        return new BatchRunResult(ExitCode.Success, collector.Issues, collector.HasMoreCellIssues, collector.SkippedRowCount);
    }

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

using Refedle.App.Cli.IO;
using Refedle.Engine;

namespace Refedle.App.Cli.Commands.Apply;

internal static class RecordProcessor
{
    public static async ValueTask<BatchRunResult> ProcessAsync<TReader, TWriter>(
        TReader reader,
        TWriter writer,
        IReadOnlyList<BatchOutputColumn> columns,
        CancellationToken ct)
        where TReader : struct, IRecordReader
        where TWriter : struct, IRecordWriter
    {
        await writer.WriteHeaderAsync(ct).ConfigureAwait(false);

        CellIssueCollector issues = new();
        int rowNumber = 0;

        while (await reader.MoveNextAsync(ct).ConfigureAwait(false))
        {
            rowNumber++;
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
                AddIssueIfAny(issues, rowNumber, column.SourceName, resolvedCell);
                writer.WriteCellData(i, resolvedCell.Cell);
            }

            await writer.WriteEndRecordAsync(ct).ConfigureAwait(false);
        }

        await writer.WriteFooterAsync(ct).ConfigureAwait(false);
        await writer.FlushAsync(ct).ConfigureAwait(false);
        return new BatchRunResult(ExitCode.Success, issues.Issues, issues.HasMore);
    }

    private static void AddIssueIfAny(
        CellIssueCollector issues, int rowNumber, string sourceName, ResolvedCellData resolvedCell)
    {
        if (!resolvedCell.HasIssue)
        {
            return;
        }

        issues.Add(rowNumber, sourceName, resolvedCell.Cell.Value, resolvedCell.Reason);
    }
}

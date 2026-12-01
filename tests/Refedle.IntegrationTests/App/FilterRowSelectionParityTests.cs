using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Json;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Types;
using Refedle.TestHelpers.IO;

namespace Refedle.IntegrationTests.App;

/// <summary>
/// The TUI and the CLI batch pipeline must select the same rows from the same file with the same
/// filter. Each side is compared with an expected value written in the test, never with the other.
/// </summary>
public sealed class FilterRowSelectionParityTests
{
    [Theory]
    [InlineData(ColumnType.Text, FilterOperator.GreaterThan, ComparisonType.Number, "999",
        "above,exponent,decimal-above,last")]
    [InlineData(ColumnType.WholeNumber, FilterOperator.GreaterThan, ComparisonType.Number, "999",
        "above,exponent,decimal-above,last")]
    [InlineData(ColumnType.WholeNumber, FilterOperator.GreaterThanOrEqual, ComparisonType.Number, "1",
        "below,equal,above,exponent,decimal-above,decimal-one,last")]
    [InlineData(ColumnType.Text, FilterOperator.LessThan, ComparisonType.Number, "999",
        "below,decimal-one")]
    [InlineData(ColumnType.WholeNumber, FilterOperator.NotEquals, ComparisonType.Text, "999",
        "below,above,exponent,decimal-above,decimal-one,empty,text,last")]
    [InlineData(ColumnType.Text, FilterOperator.Equals, ComparisonType.Number, "1000",
        "above")]
    public async Task Filter_JsonLinesWithMixedValues_TuiAndBatchSelectSameExpectedRows(
        ColumnType valueColumnType,
        FilterOperator op,
        ComparisonType comparisonType,
        string filterValue,
        string expectedIds)
    {
        // Arrange — the column type differs from the comparison type in some cases on purpose
        using TempFile file = TempFile.ReservePath(".jsonl");
        await File.WriteAllLinesAsync(file.Path,
        [
            """{"id":"below","v":998}""",
            """{"id":"equal","v":999}""",
            """{"id":"above","v":1000}""",
            "",
            """{"id":"exponent","v":1e3}""",
            """{"id":"decimal-above","v":999.5}""",
            "   ",
            """{"id":"decimal-one","v":1.0}""",
            """{"id":"empty","v":""}""",
            """{"id":"text","v":"abc"}""",
            """{"id":"null","v":null}""",
            """{"id":"missing"}""",
            "not-json",
            """{"id":"truncated","v":""",
            """{"id":"literal-null","v":"<null>"}""",
            """{"id":"last","v":2000}""",
        ]);
        TableSchema schema = new()
        {
            SourceFormat = DataFormat.JsonLines,
            Columns =
            [
                new ColumnSchema { Name = "id", Type = ColumnType.Text, ColumnIndex = 0 },
                new ColumnSchema { Name = "v", Type = valueColumnType, ColumnIndex = 1 },
            ],
        };
        IReadOnlyList<IMorphAction> actions =
            [FilterAction.Create("v", op, comparisonType, filterValue).Value];

        // Act
        string tuiIds = await SelectTuiTableIdsAsync(file.Path, schema, actions);
        string batchIds = await SelectBatchIdsAsync(file.Path, actions);

        // Assert
        tuiIds.Should().Be(expectedIds);
        batchIds.Should().Be(expectedIds);
    }

    [Theory]
    [InlineData(FilterOperator.GreaterThan, ComparisonType.Number, "999",
        "above,exponent,decimal-above,last")]
    [InlineData(FilterOperator.GreaterThanOrEqual, ComparisonType.Number, "1",
        "below,equal,above,exponent,decimal-above,decimal-one,last")]
    [InlineData(FilterOperator.LessThan, ComparisonType.Number, "999",
        "below,decimal-one")]
    [InlineData(FilterOperator.NotEquals, ComparisonType.Text, "999",
        "below,above,exponent,decimal-above,decimal-one,empty,text,last")]
    [InlineData(FilterOperator.Equals, ComparisonType.Number, "1000",
        "above")]
    public async Task Filter_DrillDownWithMixedValues_TuiAndBatchSelectSameExpectedRows(
        FilterOperator op,
        ComparisonType comparisonType,
        string filterValue,
        string expectedIds)
    {
        // Arrange — the scanned type of "v" is Text because the values are mixed
        using TempFile file = TempFile.ReservePath(".jsonl");
        await File.WriteAllLinesAsync(file.Path,
        [
            """{"orders":[{"id":"below","v":998},{"id":"equal","v":999},{"id":"above","v":1000}]}""",
            """{"orders":[{"id":"exponent","v":1e3},{"id":"decimal-above","v":999.5},{"id":"decimal-one","v":1.0}]}""",
            """{"other":1}""",
            """{"orders":[{"id":"empty","v":""},{"id":"text","v":"abc"},{"id":"null","v":null},{"id":"missing"}]}""",
            """{"orders":[{"id":"literal-null","v":"<null>"},{"id":"last","v":2000}]}""",
        ]);
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];
        IReadOnlyList<IMorphAction> actions =
            [FilterAction.Create("v", op, comparisonType, filterValue).Value];

        // Act
        string tuiIds = await SelectTuiDrillDownIdsAsync(file.Path, keyPath, actions);
        string batchIds = await SelectBatchDrillDownIdsAsync(file.Path, keyPath, actions);

        // Assert
        tuiIds.Should().Be(expectedIds);
        batchIds.Should().Be(expectedIds);
    }

    // Wired the same way as TableViewFactory.CreateJsonLinesTable, without creating a view.
    private static async Task<string> SelectTuiTableIdsAsync(
        string filePath, TableSchema schema, IReadOnlyList<IMorphAction> actions)
    {
        RowIndexer rowIndexer = new(filePath);
        rowIndexer.BuildIndex();
        // The source disposes its cache; the separate using keeps CA2000 satisfied and the
        // guarded double dispose is a no-op.
        using RowByteCache cache = new(rowIndexer);
        using JsonLinesTableSource source = new(cache, schema);
        using LazyTransformer transformer = LazyTransformer.Create(
            source,
            schema,
            actions,
            specs => new FilterRowIndexer(
                rowIndexer,
                filePath,
                [.. schema.Columns.Select(static c => Encoding.UTF8.GetBytes(c.Name))],
                specs));
        FilterRowIndexer filterIndexer = transformer.FilterRowIndexer.Should().BeOfType<FilterRowIndexer>().Subject;
        await filterIndexer.BuildIndexAsync(CancellationToken.None);

        return string.Join(",", Enumerable.Range(0, (int)transformer.TotalRows)
            .Select(row => transformer[row, 0].ToString()));
    }

    private static async Task<string> SelectTuiDrillDownIdsAsync(
        string filePath, IReadOnlyList<KeyPathSegment> keyPath, IReadOnlyList<IMorphAction> actions)
    {
        (TableSchema schema, IReadOnlyList<FocusedTableRow> rows) =
            FullAggregationScanner.Scan(filePath, DataFormat.JsonLines, keyPath).Value;
        DrillDownState drillDown = new(rows, schema, ViewMode.JsonLinesTree, keyPath, actions);
        using FocusedTableTransformer transformer = TableViewFactory.CreateFocusedSource(drillDown)
            .Should().BeOfType<FocusedTableTransformer>().Subject;
        FocusedTableFilterRowIndexer filterIndexer = transformer.FilterRowIndexer
            .Should().BeOfType<FocusedTableFilterRowIndexer>().Subject;
        await filterIndexer.BuildIndexAsync(CancellationToken.None);

        // Column 0 is the "#" pseudo column, so "id" is column 1.
        return string.Join(",", Enumerable.Range(0, (int)transformer.TotalRows)
            .Select(row => transformer[row, 1].ToString()));
    }

    private static async Task<string> SelectBatchIdsAsync(
        string filePath, IReadOnlyList<IMorphAction> actions)
    {
        string[] inputColumnNames = ["id", "v"];
        BatchOutputSchema outputSchema = ActionApplier.BuildOutputSchema(inputColumnNames, actions).Value;
        RowIndexer rowIndexer = new(filePath);
        rowIndexer.BuildIndex();
        using RowReader rowReader = new(filePath);
        using BareJsonLinesRecordReader reader = new(rowIndexer, rowReader, inputColumnNames, outputSchema);
        return await DrainSelectedIdsAsync(reader);
    }

    private static async Task<string> SelectBatchDrillDownIdsAsync(
        string filePath, IReadOnlyList<KeyPathSegment> keyPath, IReadOnlyList<IMorphAction> actions)
    {
        string[] inputColumnNames = ["id", "v"];
        BatchOutputSchema outputSchema = ActionApplier.BuildOutputSchema(inputColumnNames, actions).Value;
        RowIndexer rowIndexer = new(filePath);
        rowIndexer.BuildIndex();
        // The batch source reader disposes its RowReader; the separate using keeps CA2000
        // satisfied and the guarded double dispose is a no-op.
        using RowReader rowReader = new(filePath);
        using FullAggregationRecordReader<JsonLinesBatchSourceReader> reader = new(
            rowIndexer,
            new JsonLinesBatchSourceReader(rowReader),
            keyPath,
            inputColumnNames,
            outputSchema);
        return await DrainSelectedIdsAsync(reader);
    }

    // The readers are structs; passing one as IRecordReader boxes a copy that holds its state.
    private static async Task<string> DrainSelectedIdsAsync(IRecordReader reader)
    {
        List<string> ids = [];
        while (await reader.MoveNextAsync(CancellationToken.None))
        {
            if (!reader.EvaluateFilters())
            {
                continue;
            }

            ids.Add(reader.GetCellData(0).Value.ToString());
        }

        return string.Join(",", ids);
    }
}

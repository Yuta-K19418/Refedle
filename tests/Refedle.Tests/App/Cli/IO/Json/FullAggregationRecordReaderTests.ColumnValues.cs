using AwesomeAssertions;
using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Models.Actions;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed partial class FullAggregationRecordReaderTests
{
    [Fact]
    public async Task GetCellData_KeyOrderAndKeySetDifferBetweenRecords_ReturnsEachRecordsValuesByName()
    {
        // Arrange
        using IRecordReader reader = await BuildReaderAsync(
            ["""{"a":1,"b":2}""", """{"b":3,"a":4}""", """{"b":5}"""], KeyPath(), ["a", "b"]);

        // Act
        List<string> records = await DrainColumnsAsync(reader, 2);

        // Assert
        records.Should().Equal(["1|2", "4|3", "|5"]);
    }

    [Fact]
    public async Task GetCellData_RenamedAndRemovedColumns_ReadsBySourceName()
    {
        // Arrange — "b" is removed and "c" is renamed
        BatchOutputSchema outputSchema = new(
            [new BatchOutputColumn("c", "renamed"), new BatchOutputColumn("a", "a")], []);
        using RowReader rowReader = BuildRowReader(["""{"a":1,"b":2,"c":3}"""]);
        using IRecordReader reader = new FullAggregationRecordReader<JsonLinesBatchSourceReader>(
            new JsonLinesBatchSourceReader(rowReader, new IssueCollector()), KeyPath(), ["a", "b", "c"], outputSchema);

        // Act
        List<string> records = await DrainColumnsAsync(reader, 2);

        // Assert
        records.Should().Equal(["3|1"]);
    }

    [Fact]
    public async Task EvaluateFilters_ColumnNotInOutput_FiltersByInputColumn()
    {
        // Arrange
        FilterSpec[] filters = [new(1, ComparisonType.Text, FilterOperator.Equals, "keep")];
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("id", "id")], filters);
        using RowReader rowReader = BuildRowReader(["""{"id":1,"tag":"drop"}""", """{"id":2,"tag":"keep"}"""]);
        using FullAggregationRecordReader<JsonLinesBatchSourceReader> reader = new(
            new JsonLinesBatchSourceReader(rowReader, new IssueCollector()),
            KeyPath(), ["id", "tag"], outputSchema);

        // Act
        await reader.MoveNextAsync(default);
        bool first = reader.EvaluateFilters();
        await reader.MoveNextAsync(default);
        bool second = reader.EvaluateFilters();

        // Assert
        first.Should().BeFalse();
        second.Should().BeTrue();
    }

    [Fact]
    public async Task GetCellData_PrimitiveLeaves_ReadsTheSynthesizedRecords()
    {
        // Arrange — primitive array elements become {"value":...} records
        using IRecordReader reader = await BuildReaderAsync(
            ["""{"tags":["x",2,null,true]}""", """{"tags":["y"]}"""], KeyPath("tags"), ["value"]);

        // Act
        List<string> records = await DrainColumnsAsync(reader, 1);

        // Assert
        records.Should().Equal(["x", "2", "", "true", "y"]);
    }
}

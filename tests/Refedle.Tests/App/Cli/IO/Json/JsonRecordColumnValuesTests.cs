using System.Diagnostics;
using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO;
using Refedle.Engine.Models.Actions;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed class JsonRecordColumnValuesTests : IDisposable
{
    private readonly PooledValueBuffer _valueBuffer = new();

    public void Dispose() => _valueBuffer.Dispose();

    [Theory]
    [InlineData("""{"a":1,"a":2}""", CellPresence.Value, "1")]
    [InlineData("""{"a":null,"a":2}""", CellPresence.Null, "")]
    [InlineData("""{"\u0061":1}""", CellPresence.Value, "1")]
    [InlineData("""{"\u0061":1,"a":2}""", CellPresence.Value, "1")]
    [InlineData("""{"b":1}""", CellPresence.Missing, "")]
    [InlineData("{}", CellPresence.Missing, "")]
    [InlineData("""{"a":null}""", CellPresence.Null, "")]
    [InlineData("""{"a":""}""", CellPresence.Value, "")]
    [InlineData("""{"a":1.50}""", CellPresence.Value, "1.50")]
    [InlineData("""{"a":true}""", CellPresence.Value, "true")]
    [InlineData("""{"a":{"b":[1]}}""", CellPresence.Value, """{"b":[1]}""")]
    [InlineData("""{"a":[1,{"b":2}]}""", CellPresence.Value, """[1,{"b":2}]""")]
    [InlineData("""{"b":{"a":1}}""", CellPresence.Missing, "")]
    [InlineData("""{"b":{"nested":1},"a":2}""", CellPresence.Value, "2")]
    [InlineData("""{"a":1,"b":2,"a":3}""", CellPresence.Value, "1")]
    public void GetCellData_AfterRead_ReturnsTheColumnValue(string record, CellPresence presence, string text)
    {
        // Arrange
        JsonRecordColumnValues values = Create(["a"], ["a"], []);
        values.Read(Record(record));

        // Act
        (CellPresence presence, string text) cell = Cell(values, 0);

        // Assert
        cell.Should().Be((presence, text));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void GetCellData_EmptyOrWhitespaceKey_ReturnsTheColumnValue(string key)
    {
        // Arrange
        JsonRecordColumnValues values = Create([key], [key], []);
        values.Read(Record($$"""{"other":1,"{{key}}":2}"""));

        // Act
        (CellPresence presence, string text) cell = Cell(values, 0);

        // Assert
        cell.Should().Be((CellPresence.Value, "2"));
    }

    [Fact]
    public void GetCellData_OutputColumnsReorderedAndRepeated_ReadsBySourceName()
    {
        // Arrange
        JsonRecordColumnValues values = Create(["a", "b", "c"], ["c", "a", "c"], []);
        values.Read(Record("""{"b":2,"c":3,"a":1}"""));

        // Act
        (CellPresence presence, string text)[] cells = [Cell(values, 0), Cell(values, 1), Cell(values, 2)];

        // Assert
        cells.Should().Equal((CellPresence.Value, "3"), (CellPresence.Value, "1"), (CellPresence.Value, "3"));
    }

    [Fact]
    public void Read_NextRecordLacksTheKey_DropsThePreviousValue()
    {
        // Arrange
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "1")];
        JsonRecordColumnValues values = Create(["a"], ["a"], filters);
        values.Read(Record("""{"a":1}"""));

        // Act
        values.Read(Record("""{"b":2}"""));

        // Assert
        Cell(values, 0).Should().Be((CellPresence.Missing, ""));
        values.EvaluateFilters().Should().BeFalse();
    }

    [Theory]
    [InlineData("1")]
    [InlineData("[1]")]
    public void Read_NextRecordIsNotAnObject_DropsThePreviousValue(string record)
    {
        // Arrange
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "1")];
        JsonRecordColumnValues values = Create(["a"], ["a"], filters);
        values.Read(Record("""{"a":1}"""));

        // Act
        values.Read(Record(record));

        // Assert
        Cell(values, 0).Should().Be((CellPresence.Missing, ""));
        values.EvaluateFilters().Should().BeFalse();
    }

    [Theory]
    [InlineData("""{"a":"x"}""", "x", true)]
    [InlineData("""{"a":"y"}""", "x", false)]
    [InlineData("""{"a":"x","a":"y"}""", "x", true)]
    [InlineData("""{"a":""}""", "", true)]
    [InlineData("""{"b":""}""", "", false)]
    [InlineData("""{"a":null}""", "<null>", false)]
    [InlineData("""{"a":{"b":1}}""", "{Object: 1 properties}", true)]
    [InlineData("""{"a":[1,2]}""", "[Array: 2 items]", true)]
    public void EvaluateFilters_ValueKind_ComparesItsDisplayText(string record, string filterValue, bool expected)
    {
        // Arrange
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, filterValue)];
        JsonRecordColumnValues values = Create(["a"], ["a"], filters);
        values.Read(Record(record));

        // Act
        bool matched = values.EvaluateFilters();

        // Assert
        matched.Should().Be(expected);
    }

    [Theory]
    [InlineData("1", "2", true)]
    [InlineData("1", "3", false)]
    [InlineData("0", "2", false)]
    public void EvaluateFilters_SeveralFiltersOnColumnsNotInOutput_RequiresAll(string first, string second, bool expected)
    {
        // Arrange
        FilterSpec[] filters =
        [
            new(1, ComparisonType.Text, FilterOperator.Equals, first),
            new(2, ComparisonType.Text, FilterOperator.Equals, second),
        ];
        JsonRecordColumnValues values = Create(["a", "b", "c"], ["a"], filters);
        values.Read(Record("""{"a":0,"b":1,"c":2}"""));

        // Act
        bool matched = values.EvaluateFilters();

        // Assert
        matched.Should().Be(expected);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void EvaluateFilters_SourceColumnIndexOutsideInput_IgnoresFilter(int sourceColumnIndex)
    {
        // Arrange
        FilterSpec[] filters = [new(sourceColumnIndex, ComparisonType.Text, FilterOperator.Equals, "x")];
        JsonRecordColumnValues values = Create(["a"], ["a"], filters);
        values.Read(Record("""{"a":1}"""));

        // Act
        bool matched = values.EvaluateFilters();

        // Assert
        matched.Should().BeTrue();
    }

    [Theory]
    [InlineData("""{"a":1,"a":2,"b":3}""", CellPresence.Value, "1")]
    [InlineData("""{"a":null,"a":2,"b":3}""", CellPresence.Null, "")]
    public void GetCellData_DuplicateBeforeLastUsedColumn_StillReadsTheLaterColumn(string record, CellPresence presence, string text)
    {
        // Arrange — the second "a" must not count as another found column
        JsonRecordColumnValues values = Create(["a", "b"], ["a", "b"], []);
        values.Read(Record(record));

        // Act
        (CellPresence presence, string text)[] cells = [Cell(values, 0), Cell(values, 1)];

        // Assert
        cells.Should().Equal((presence, text), (CellPresence.Value, "3"));
    }

    [Fact]
    public void GetCellData_DuplicateAfterEveryUsedColumnIsFound_KeepsTheFirstValue()
    {
        // Arrange — reading stops at "b", so neither later "a" is reached
        JsonRecordColumnValues values = Create(["a", "b", "c"], ["a", "b"], []);
        values.Read(Record("""{"a":1,"b":2,"c":3,"a":4}"""));

        // Act
        (CellPresence presence, string text)[] cells = [Cell(values, 0), Cell(values, 1)];

        // Assert
        cells.Should().Equal((CellPresence.Value, "1"), (CellPresence.Value, "2"));
    }

    [Theory]
    [InlineData("""{"a":1,"b":2}""", "1", true)]
    [InlineData("""{"a":2,"b":1}""", "1", false)]
    public void EvaluateFilters_ColumnAlsoInOutput_ReadsTheSameValue(string record, string filterValue, bool expected)
    {
        // Arrange
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, filterValue)];
        JsonRecordColumnValues values = Create(["a", "b"], ["a"], filters);
        values.Read(Record(record));

        // Act
        bool matched = values.EvaluateFilters();

        // Assert
        matched.Should().Be(expected);
    }

    [Fact]
    public void EvaluateFilters_NoOutputColumns_StillReadsTheFilterColumn()
    {
        // Arrange
        FilterSpec[] filters = [new(1, ComparisonType.Text, FilterOperator.Equals, "2")];
        JsonRecordColumnValues values = Create(["a", "b"], [], filters);
        values.Read(Record("""{"a":1,"b":2}"""));

        // Act
        bool matched = values.EvaluateFilters();

        // Assert
        matched.Should().BeTrue();
    }

    [Fact]
    public void Read_NoOutputColumnsAndNoFilters_DoesNotReadTheRecord()
    {
        // Arrange — reading these bytes as JSON would throw
        JsonRecordColumnValues values = Create(["a"], [], []);

        // Act
        Action act = () => values.Read(Record("not valid json"));

        // Assert
        act.Should().NotThrow();
        values.EvaluateFilters().Should().BeTrue();
    }

    [Fact]
    public void Read_RecordAfterOneMissingSomeColumns_ReturnsTheNewRecordsValues()
    {
        // Arrange
        JsonRecordColumnValues values = Create(["a", "b"], ["a", "b"], []);
        values.Read(Record("""{"a":1}"""));

        // Act
        values.Read(Record("""{"b":2,"a":3}"""));

        // Assert
        new[] { Cell(values, 0), Cell(values, 1) }.Should().Equal((CellPresence.Value, "3"), (CellPresence.Value, "2"));
    }

    [Fact]
    public void Constructor_SourceNameNotInInputColumns_ThrowsUnreachableException()
    {
        // Arrange
        string[] inputColumnNames = ["a"];

        // Act
        Func<JsonRecordColumnValues> act = () => Create(inputColumnNames, ["b"], []);

        // Assert
        act.Should().Throw<UnreachableException>();
    }

    private static JsonRawBytes Record(string json) => Encoding.UTF8.GetBytes(json);

    private static JsonRecordColumnValues Create(
        IReadOnlyList<string> inputColumnNames,
        IReadOnlyList<string> outputColumnNames,
        IReadOnlyList<FilterSpec> filters) =>
        new(inputColumnNames, new BatchOutputSchema([.. outputColumnNames.Select(n => new BatchOutputColumn(n, n))], filters));

    private (CellPresence presence, string text) Cell(JsonRecordColumnValues values, int outputColumnIndex)
    {
        CellData cell = values.GetCellData(outputColumnIndex, _valueBuffer);
        return (cell.Presence, cell.Value.ToString());
    }
}

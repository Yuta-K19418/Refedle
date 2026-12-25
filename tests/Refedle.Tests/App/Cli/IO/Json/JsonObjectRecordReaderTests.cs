using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.Models.Actions;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed class JsonObjectRecordReaderTests
{
    private const string ColumnName = "value";

    private static JsonRawBytes Row(string rowJson) => Encoding.UTF8.GetBytes(rowJson);

    [Fact]
    public async Task MoveNextAsync_YieldsAllRowsInOrderThenStops()
    {
        // Arrange
        JsonRawBytes[] rows = [Row("""{"value":"a"}"""), Row("""{"value":"b"}"""), Row("""{"value":"c"}""")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);

        // Act
        bool first = await reader.MoveNextAsync(default);
        string firstValue = reader.GetCellData(0).Value.ToString();
        bool second = await reader.MoveNextAsync(default);
        string secondValue = reader.GetCellData(0).Value.ToString();
        bool third = await reader.MoveNextAsync(default);
        string thirdValue = reader.GetCellData(0).Value.ToString();
        bool fourth = await reader.MoveNextAsync(default);

        // Assert
        first.Should().BeTrue();
        firstValue.Should().Be("a");
        second.Should().BeTrue();
        secondValue.Should().Be("b");
        third.Should().BeTrue();
        thirdValue.Should().Be("c");
        fourth.Should().BeFalse();
    }

    [Fact]
    public async Task CurrentId_ReturnsTheOneBasedItemNumber()
    {
        // Arrange
        JsonRawBytes[] rows = [Row("""{"value":"a"}"""), Row("""{"value":"b"}""")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);

        // Act
        await reader.MoveNextAsync(default);
        string first = reader.CurrentId;
        await reader.MoveNextAsync(default);
        string second = reader.CurrentId;

        reader.Dispose();

        // Assert
        first.Should().Be("Item 1");
        second.Should().Be("Item 2");
    }

    [Fact]
    public async Task MoveNextAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        JsonRawBytes[] rows = [Row("""{"value":1}""")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);
        reader.Dispose();

        // Act
        Func<Task<bool>> act = async () => await reader.MoveNextAsync(default);

        // Assert
        await act.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task MoveNextAsync_WithNoRows_ReturnsFalse()
    {
        // Arrange
        JsonRawBytes[] rows = [];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);

        // Act
        bool hasNext = await reader.MoveNextAsync(default);

        // Assert
        hasNext.Should().BeFalse();
    }

    [Fact]
    public async Task MoveNextAsync_WithCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        JsonRawBytes[] rows = [Row("""{"value":1}""")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act
        Func<Task<bool>> act = async () => await reader.MoveNextAsync(cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task EvaluateFilters_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        JsonRawBytes[] rows = [Row("""{"value":1}""")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);
        await reader.MoveNextAsync(default);
        reader.Dispose();

        // Act
        Func<bool> act = () => reader.EvaluateFilters();

        // Assert
        act.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void GetCellData_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        JsonRawBytes[] rows = [Row("""{"value":1}""")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);
        reader.Dispose();

        // Act
        Action act = () => { _ = reader.GetCellData(0); };

        // Assert
        act.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public async Task EvaluateFilters_MatchingStringFilter_ReturnsTrue()
    {
        // Arrange
        JsonRawBytes[] rows = [Row("""{"value":"hello"}""")];
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "hello")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task EvaluateFilters_NonMatchingStringFilter_ReturnsFalse()
    {
        // Arrange
        JsonRawBytes[] rows = [Row("""{"value":"hello"}""")];
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "world")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().BeFalse();
    }

    // JSON null has Null presence, which the reader rejects.
    [Fact]
    public async Task EvaluateFilters_NullJsonValue_ReturnsFalse()
    {
        // Arrange
        JsonRawBytes[] rows = [Row("""{"value":null}""")];
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.NotEquals, "a")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().BeFalse();
    }

    [Theory]
    [InlineData("<null>")]
    [InlineData("<error>")]
    public async Task EvaluateFilters_LiteralPlaceholderString_IsEvaluatedAsRealValue(string literal)
    {
        // Arrange — the string is an ordinary value, so NotEquals "a" matches it
        JsonRawBytes[] rows = [Row($$"""{"value":"{{literal}}"}""")];
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.NotEquals, "a")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().BeTrue();
    }

    // A filter whose source column index is absent from the input schema is ignored, not rejected.
    [Fact]
    public async Task EvaluateFilters_FilterColumnAbsentFromInputSchema_IgnoresFilter()
    {
        // Arrange
        JsonRawBytes[] rows = [Row("""{"value":1}""")];
        FilterSpec[] filters = [new(9, ComparisonType.Text, FilterOperator.Equals, "anything")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using JsonObjectRecordReader reader = new(rows, inputColumnNames, outputSchema);
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task GetCellData_KeyOrderAndKeySetDifferBetweenRecords_ReturnsEachRecordsValuesByName()
    {
        // Arrange
        JsonRawBytes[] records = [Row("""{"a":1,"b":2}"""), Row("""{"b":3,"a":4}"""), Row("""{"b":5}""")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas(["a", "b"]);
        using JsonObjectRecordReader reader = new(records, inputColumnNames, outputSchema);

        // Act
        await reader.MoveNextAsync(default);
        string first = $"{reader.GetCellData(0).Value}|{reader.GetCellData(1).Value}";
        await reader.MoveNextAsync(default);
        string second = $"{reader.GetCellData(0).Value}|{reader.GetCellData(1).Value}";
        await reader.MoveNextAsync(default);
        string third = $"{reader.GetCellData(0).Value}|{reader.GetCellData(1).Value}";

        // Assert
        new[] { first, second, third }.Should().Equal("1|2", "4|3", "|5");
    }

    [Fact]
    public async Task GetCellData_RenamedAndRemovedColumns_ReadsBySourceName()
    {
        // Arrange — "b" is removed and "c" is renamed
        JsonRawBytes[] records = [Row("""{"a":1,"b":2,"c":3}""")];
        BatchOutputSchema outputSchema = new(
            [new BatchOutputColumn("c", "renamed"), new BatchOutputColumn("a", "a")], []);
        using JsonObjectRecordReader reader = new(records, ["a", "b", "c"], outputSchema);

        // Act
        await reader.MoveNextAsync(default);
        string cells = $"{reader.GetCellData(0).Value}|{reader.GetCellData(1).Value}";

        // Assert
        cells.Should().Be("3|1");
    }

    [Fact]
    public async Task EvaluateFilters_ColumnNotInOutput_FiltersByInputColumn()
    {
        // Arrange
        JsonRawBytes[] records = [Row("""{"id":1,"tag":"drop"}"""), Row("""{"id":2,"tag":"keep"}""")];
        FilterSpec[] filters = [new(1, ComparisonType.Text, FilterOperator.Equals, "keep")];
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("id", "id")], filters);
        using JsonObjectRecordReader reader = new(records, ["id", "tag"], outputSchema);

        // Act
        await reader.MoveNextAsync(default);
        bool first = reader.EvaluateFilters();
        await reader.MoveNextAsync(default);
        bool second = reader.EvaluateFilters();

        // Assert
        first.Should().BeFalse();
        second.Should().BeTrue();
    }

    private static (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) BuildSchemas() =>
        BuildSchemas([ColumnName]);

    private static (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) BuildSchemas(IReadOnlyList<string> columnNames)
        => BuildSchemas(columnNames, []);

    private static (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) BuildSchemas(
        IReadOnlyList<string> columnNames,
        IReadOnlyList<FilterSpec> filters)
    {
        BatchOutputSchema outputSchema = new([.. columnNames.Select(name => new BatchOutputColumn(name, name))], filters);
        return (columnNames, outputSchema);
    }
}

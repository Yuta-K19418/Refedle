using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO.Json;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Models.Actions;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed class BareJsonLinesRecordReaderTests
{
    private const string ColumnName = "value";

    [Fact]
    public async Task GetCellData_NumberToken_ReturnsValueRaw()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"value":1.50}""");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            CellData cell = reader.GetCellData(0);

            // Assert
            cell.Presence.Should().Be(CellPresence.Value);
            cell.Encoding.Should().Be(CellEncoding.Raw);
            cell.Value.ToString().Should().Be("1.50");
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task GetCellData_ObjectToken_ReturnsValueRaw()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"value":{"a":1}}""");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            CellData cell = reader.GetCellData(0);

            // Assert
            cell.Presence.Should().Be(CellPresence.Value);
            cell.Encoding.Should().Be(CellEncoding.Raw);
            cell.Value.ToString().Should().Be("""{"a":1}""");
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task GetCellData_ArrayToken_ReturnsValueRaw()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"value":[1,2,3]}""");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            CellData cell = reader.GetCellData(0);

            // Assert
            cell.Presence.Should().Be(CellPresence.Value);
            cell.Encoding.Should().Be(CellEncoding.Raw);
            cell.Value.ToString().Should().Be("[1,2,3]");
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task GetCellData_StringToken_ReturnsValuePlainText()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"value":"hello"}""");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            CellData cell = reader.GetCellData(0);

            // Assert
            cell.Presence.Should().Be(CellPresence.Value);
            cell.Encoding.Should().Be(CellEncoding.PlainText);
            cell.Value.ToString().Should().Be("hello");
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task GetCellData_BooleanToken_ReturnsValueBoolean()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"value":true}""");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            CellData cell = reader.GetCellData(0);

            // Assert
            cell.Presence.Should().Be(CellPresence.Value);
            cell.Encoding.Should().Be(CellEncoding.Boolean);
            cell.Value.ToString().Should().Be("true");
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task GetCellData_FalseToken_ReturnsValueBoolean()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"value":false}""");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            CellData cell = reader.GetCellData(0);

            // Assert
            cell.Presence.Should().Be(CellPresence.Value);
            cell.Encoding.Should().Be(CellEncoding.Boolean);
            cell.Value.ToString().Should().Be("false");
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task GetCellData_NullToken_ReturnsNullPresence()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"value":null}""");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            CellData cell = reader.GetCellData(0);

            // Assert
            cell.Presence.Should().Be(CellPresence.Null);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task GetCellData_MissingProperty_ReturnsMissingPresence()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"other":1}""");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            CellData cell = reader.GetCellData(0);

            // Assert
            cell.Presence.Should().Be(CellPresence.Missing);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task GetCellData_MalformedJson_ReturnsInvalidPresence()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, "not valid json");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            CellData cell = reader.GetCellData(0);

            // Assert
            cell.Presence.Should().Be(CellPresence.Invalid);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task MoveNextAsync_AcrossBatchSizedInput_ReturnsEveryLineOnceInOrder()
    {
        // Arrange — 2,500 lines exceed the 1000-line batch size the reader used to buffer.
        const int lineCount = 2_500;
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(filePath, Enumerable.Range(0, lineCount).Select(i => $$"""{"id":{{i}},"value":"v{{i}}"}"""));
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) = BuildSchemas(["id", "value"]);
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);

            // Act
            List<string> rows = await DrainRowsAsync(reader);

            // Assert
            rows.Should().Equal(Enumerable.Range(0, lineCount).Select(i => $"{i}|v{i}"));
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void ThrowIfDisposed_AfterDispose_ThrowsWithConcreteTypeName()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"value":1.50}""");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            reader.Dispose();

            // Act
            Action act = () => reader.ThrowIfDisposed();

            // Assert
            ObjectDisposedException exception = act.Should().Throw<ObjectDisposedException>().Which;
            exception.ObjectName.Should().Be(typeof(BareJsonLinesRecordReader).FullName);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    // JSON null has Null presence, which the reader rejects.
    [Fact]
    public async Task EvaluateFilters_NullJsonValue_ReturnsFalse()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"value":null}""");
            using RowReader rowReader = new(filePath);
            FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.NotEquals, "a")];
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            bool result = reader.EvaluateFilters();

            // Assert
            result.Should().BeFalse();
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    // A non-object line has Invalid presence, which the reader rejects.
    [Fact]
    public async Task EvaluateFilters_MalformedJsonValue_ReturnsFalse()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, "not valid json");
            using RowReader rowReader = new(filePath);
            FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.NotEquals, "a")];
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            bool result = reader.EvaluateFilters();

            // Assert
            result.Should().BeFalse();
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Theory]
    [InlineData("<null>")]
    [InlineData("<error>")]
    public async Task EvaluateFilters_LiteralPlaceholderString_IsEvaluatedAsRealValue(string literal)
    {
        // Arrange — the string is an ordinary value, so NotEquals "a" matches it
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, $$"""{"value":"{{literal}}"}""");
            using RowReader rowReader = new(filePath);
            FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.NotEquals, "a")];
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            bool result = reader.EvaluateFilters();

            // Assert
            result.Should().BeTrue();
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    // A filter whose source column index is absent from the input schema is ignored, not rejected.
    [Fact]
    public async Task EvaluateFilters_FilterColumnAbsentFromInputSchema_IgnoresFilter()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"value":1}""");
            using RowReader rowReader = new(filePath);
            FilterSpec[] filters = [new(9, ComparisonType.Text, FilterOperator.Equals, "anything")];
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            bool result = reader.EvaluateFilters();

            // Assert
            result.Should().BeTrue();
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task EvaluateFilters_MatchingStringFilter_ReturnsTrue()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, """{"value":"hello"}""");
            using RowReader rowReader = new(filePath);
            FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "hello")];
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            await reader.MoveNextAsync(default);

            // Act
            bool result = reader.EvaluateFilters();

            // Assert
            result.Should().BeTrue();
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    // Leading empty and whitespace-only lines are skipped before the first JSON object,
    // exercising StringUtility.IsWhiteSpace at its production call site.
    [Fact]
    public async Task MoveNextAsync_LeadingEmptyAndWhitespaceLines_SkipsToFirstObject()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, "\n \t\n{\"value\":1}\n");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);

            // Act
            bool hasObject = await reader.MoveNextAsync(default);

            // Assert
            hasObject.Should().BeTrue();
            reader.GetCellData(0).Value.ToString().Should().Be("1");
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task MoveNextAsync_AfterExhaustion_KeepsReturningFalse()
    {
        // Arrange — a single line: the first call consumes it and every later call returns false.
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, "{\"value\":1}\n");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);

            // Act
            bool[] results =
            [
                await reader.MoveNextAsync(default),
                await reader.MoveNextAsync(default),
                await reader.MoveNextAsync(default),
            ];

            // Assert
            results.Should().Equal([true, false, false]);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task MoveNextAsync_WithCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, "{\"value\":1}\n");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            using CancellationTokenSource cts = new();
            cts.Cancel();

            // Act
            Func<Task<bool>> act = async () => await reader.MoveNextAsync(cts.Token);

            // Assert
            await act.Should().ThrowAsync<OperationCanceledException>();
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task MoveNextAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, "{\"value\":1}\n");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            reader.Dispose();

            // Act
            Func<Task<bool>> act = async () => await reader.MoveNextAsync(default);

            // Assert
            await act.Should().ThrowAsync<ObjectDisposedException>();
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task MoveNextAsync_WithUtf8BomOnFirstLine_ReadsTheFirstObjectOnly()
    {
        // Arrange — the BOM prefixes the first line and must not become part of its raw JSON bytes.
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(
                filePath,
                [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("""{"value":7}""" + "\n")]);
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);

            // Act
            bool first = await reader.MoveNextAsync(default);
            CellData cell = reader.GetCellData(0);
            CellPresence presence = cell.Presence;
            string value = cell.Value.ToString();
            bool second = await reader.MoveNextAsync(default);

            // Assert
            first.Should().BeTrue();
            presence.Should().Be(CellPresence.Value);
            value.Should().Be("7");
            second.Should().BeFalse();
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task MoveNextAsync_CancelledCallThenRetryWithLiveToken_ReturnsLinesFromTheFirst()
    {
        // Arrange — the cancelled call must consume no line, so the retry resumes at the first line.
        string filePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(filePath, "{\"value\":1}\n{\"value\":2}\n");
            using RowReader rowReader = new(filePath);
            (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
            using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema);
            using CancellationTokenSource cts = new();
            cts.Cancel();

            // Act & Assert: the cancelled call must happen before either retry.
            Func<Task<bool>> cancelled = async () => await reader.MoveNextAsync(cts.Token);
            await cancelled.Should().ThrowAsync<OperationCanceledException>();
            bool second = await reader.MoveNextAsync(default);
            string firstValue = reader.GetCellData(0).Value.ToString();
            bool third = await reader.MoveNextAsync(default);
            string secondValue = reader.GetCellData(0).Value.ToString();
            bool fourth = await reader.MoveNextAsync(default);

            // Assert
            second.Should().BeTrue();
            firstValue.Should().Be("1");
            third.Should().BeTrue();
            secondValue.Should().Be("2");
            fourth.Should().BeFalse();
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    // Drains the reader without a loop in the test body (testing rules forbid control flow there).
    // The struct is passed by value; the copy shares the underlying enumerator, so the drain works
    // and the caller keeps its own using/dispose.
    private static async Task<List<string>> DrainRowsAsync(BareJsonLinesRecordReader reader)
    {
        List<string> rows = [];
        while (await reader.MoveNextAsync(default))
        {
            rows.Add($"{reader.GetCellData(0).Value}|{reader.GetCellData(1).Value}");
        }

        return rows;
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

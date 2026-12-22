using System.Diagnostics;
using System.Text;
using AwesomeAssertions;
using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Models.Actions;
using Refedle.TestHelpers.IO;

namespace Refedle.Tests.App.Cli.IO.Json;

public sealed class BareJsonLinesRecordReaderTests
{
    private const string ColumnName = "value";

    [Fact]
    public async Task GetCellData_NumberToken_ReturnsValueRaw()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":1.50}""");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(0);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.Raw);
        cell.Value.ToString().Should().Be("1.50");
    }

    [Fact]
    public async Task GetCellData_ObjectToken_ReturnsValueRaw()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":{"a":1}}""");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(0);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.Raw);
        cell.Value.ToString().Should().Be("""{"a":1}""");
    }

    [Fact]
    public async Task GetCellData_ArrayToken_ReturnsValueRaw()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":[1,2,3]}""");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(0);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.Raw);
        cell.Value.ToString().Should().Be("[1,2,3]");
    }

    [Fact]
    public async Task GetCellData_StringToken_ReturnsValuePlainText()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":"hello"}""");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(0);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.PlainText);
        cell.Value.ToString().Should().Be("hello");
    }

    [Fact]
    public async Task GetCellData_BooleanToken_ReturnsValueBoolean()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":true}""");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(0);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.Boolean);
        cell.Value.ToString().Should().Be("true");
    }

    [Fact]
    public async Task GetCellData_FalseToken_ReturnsValueBoolean()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":false}""");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(0);

        // Assert
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Encoding.Should().Be(CellEncoding.Boolean);
        cell.Value.ToString().Should().Be("false");
    }

    [Fact]
    public async Task GetCellData_NullToken_ReturnsNullPresence()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":null}""");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(0);

        // Assert
        cell.Presence.Should().Be(CellPresence.Null);
    }

    [Fact]
    public async Task GetCellData_MissingProperty_ReturnsMissingPresence()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"other":1}""");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(0);

        // Assert
        cell.Presence.Should().Be(CellPresence.Missing);
    }

    [Fact]
    public async Task MoveNextAsync_AcrossBatchSizedInput_ReturnsEveryLineOnceInOrder()
    {
        // Arrange — 2,500 lines exceed the 1000-line batch size the reader used to buffer.
        const int lineCount = 2_500;
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllLines(filePath, Enumerable.Range(0, lineCount).Select(i => $$"""{"id":{{i}},"value":"v{{i}}"}"""));
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) = BuildSchemas(["id", "value"]);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());

        // Act
        List<string> rows = await DrainRowsAsync(reader);

        // Assert
        rows.Should().Equal(Enumerable.Range(0, lineCount).Select(i => $"{i}|v{i}"));
    }

    [Fact]
    public void ThrowIfDisposed_AfterDispose_ThrowsWithConcreteTypeName()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":1.50}""");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        reader.Dispose();

        // Act
        Action act = () => reader.ThrowIfDisposed();

        // Assert
        ObjectDisposedException exception = act.Should().Throw<ObjectDisposedException>().Which;
        exception.ObjectName.Should().Be(typeof(BareJsonLinesRecordReader).FullName);
    }

    // JSON null has Null presence, which the reader rejects.
    [Fact]
    public async Task EvaluateFilters_NullJsonValue_ReturnsFalse()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":null}""");
        using RowReader rowReader = new(filePath);
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.NotEquals, "a")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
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
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, $$"""{"value":"{{literal}}"}""");
        using RowReader rowReader = new(filePath);
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.NotEquals, "a")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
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
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":1}""");
        using RowReader rowReader = new(filePath);
        FilterSpec[] filters = [new(9, ComparisonType.Text, FilterOperator.Equals, "anything")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task EvaluateFilters_MatchingStringFilter_ReturnsTrue()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":"hello"}""");
        using RowReader rowReader = new(filePath);
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "hello")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().BeTrue();
    }

    // Leading empty and whitespace-only lines are skipped before the first JSON object,
    // exercising StringUtility.IsWhiteSpace at its production call site.
    [Fact]
    public async Task MoveNextAsync_LeadingEmptyAndWhitespaceLines_SkipsToFirstObject()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, "\n \t\n{\"value\":1}\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());

        // Act
        bool hasObject = await reader.MoveNextAsync(default);

        // Assert
        hasObject.Should().BeTrue();
        reader.GetCellData(0).Value.ToString().Should().Be("1");
    }

    [Fact]
    public async Task MoveNextAsync_AfterExhaustion_KeepsReturningFalse()
    {
        // Arrange — a single line: the first call consumes it and every later call returns false.
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, "{\"value\":1}\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());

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

    [Fact]
    public async Task MoveNextAsync_WithCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, "{\"value\":1}\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act
        Func<Task<bool>> act = async () => await reader.MoveNextAsync(cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task MoveNextAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, "{\"value\":1}\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        reader.Dispose();

        // Act
        Func<Task<bool>> act = async () => await reader.MoveNextAsync(default);

        // Assert
        await act.Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task MoveNextAsync_WithUtf8BomOnFirstLine_ReadsTheFirstObjectOnly()
    {
        // Arrange — the BOM prefixes the first line and must not become part of its raw JSON bytes.
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllBytes(
            filePath,
            [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("""{"value":7}""" + "\n")]);
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());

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

    [Fact]
    public async Task MoveNextAsync_CancelledCallThenRetryWithLiveToken_ReturnsLinesFromTheFirst()
    {
        // Arrange — the cancelled call must consume no line, so the retry resumes at the first line.
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, "{\"value\":1}\n{\"value\":2}\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act: the cancelled call must happen before either retry.
        Func<Task<bool>> cancelled = async () => await reader.MoveNextAsync(cts.Token);

        // Assert
        await cancelled.Should().ThrowAsync<OperationCanceledException>();

        // Act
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

    [Theory]
    [InlineData("""{"value":1,"other":}""")]
    [InlineData("""{"value":1,"other":{"a":[1,}}""")]
    [InlineData("""{"value":1,}""")]
    [InlineData("""{"value":1""")]
    [InlineData("""{"value":"x""")]
    [InlineData("""{"value":1} garbage""")]
    [InlineData("""{"value":1}{}""")]
    [InlineData("""{"value":1},""")]
    [InlineData("not valid json")]
    [InlineData("[1,2]")]
    [InlineData("""[{"value":1}]""")]
    [InlineData("123")]
    [InlineData("\"abc\"")]
    [InlineData("true")]
    [InlineData("null")]
    public async Task MoveNextAsync_LineThatIsNotOneJsonObject_SkipsIt(string line)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, line + "\n{\"value\":2}\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());

        // Act
        List<string> values = await DrainValuesAsync(reader);

        // Assert
        values.Should().Equal(["2"]);
    }

    [Theory]
    [InlineData("""{"value":1}   """)]
    [InlineData("{\"value\":1}\t")]
    [InlineData("{\"value\":1}\r")]
    [InlineData("""  {"value":1}""")]
    public async Task MoveNextAsync_ObjectSurroundedByWhitespace_ReturnsIt(string line)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, line + "\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());

        // Act
        List<string> values = await DrainValuesAsync(reader);

        // Assert
        values.Should().Equal(["1"]);
    }

    [Theory]
    [InlineData("{\"value\":1}\n\n[1]\n \t\nbroken\n{\"value\":2}\n", new[] { "1", "2" })]
    [InlineData("{\"value\":1}\r\n{\"value\":2} x\r\n{\"value\":3}\r\n", new[] { "1", "3" })]
    [InlineData("{\"value\":1}\n{\"value\":2", new[] { "1" })]
    [InlineData("broken\n[1]\n{\"value\":", new string[0])]
    public async Task MoveNextAsync_MixedContent_ReturnsOnlyTheObjectsInOrder(string content, string[] expected)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, content);
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());

        // Act
        List<string> values = await DrainValuesAsync(reader);

        // Assert
        values.Should().Equal(expected);
    }

    [Fact]
    public async Task MoveNextAsync_LineWithInvalidUtf8InLaterString_SkipsIt()
    {
        // Arrange — 0xFF never occurs in UTF-8, and it sits behind the column that is read.
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllBytes(
            filePath,
            [.. "{\"value\":1,\"other\":\""u8, 0xFF, .. "\"}\n{\"value\":2}\n"u8]);
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());

        // Act
        List<string> values = await DrainValuesAsync(reader);

        // Assert
        values.Should().Equal(["2"]);
    }

    // The first occurrence of a duplicated key wins, even when it is null.
    [Theory]
    [InlineData("""{"value":1,"value":2}""", CellPresence.Value, "1")]
    [InlineData("""{"value":null,"value":2}""", CellPresence.Null, "")]
    public async Task GetCellData_DuplicateKey_ReturnsFirstValue(string line, CellPresence presence, string text)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, line + "\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(0);

        // Assert
        cell.Presence.Should().Be(presence);
        cell.Value.ToString().Should().Be(text);
    }

    [Theory]
    [InlineData("""{"value":1,"value":2}""", false)]
    [InlineData("""{"value":2,"value":1}""", true)]
    [InlineData("""{"value":null,"value":2}""", false)]
    public async Task EvaluateFilters_DuplicateKey_UsesFirstValue(string line, bool expected)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, line + "\n");
        using RowReader rowReader = new(filePath);
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "2")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().Be(expected);
    }

    // Filters compare the cell's display text: the decoded string, "True"/"False" for
    // booleans, and the collapsed previews for objects and arrays.
    [Theory]
    [InlineData("""{"value":true}""", "True")]
    [InlineData("""{"value":false}""", "False")]
    [InlineData("""{"value":{"a":1,"b":2}}""", "{Object: 2 properties}")]
    [InlineData("""{"value":[1,2,3]}""", "[Array: 3 items]")]
    [InlineData("""{"value":"a\n\u0062"}""", "a\nb")]
    [InlineData("""{"value":1.50}""", "1.50")]
    public async Task EvaluateFilters_ValueKind_ComparesItsDisplayText(string line, string filterValue)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, line + "\n");
        using RowReader rowReader = new(filePath);
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, filterValue)];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task EvaluateFilters_NumberWithTrailingZero_DoesNotEqualShortNotation()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":1.50}""");
        using RowReader rowReader = new(filePath);
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "1.5")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task GetCellData_KeyAbsentAfterPreviousRow_ReturnsMissing()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, "{\"id\":1,\"value\":\"a\"}\n{\"id\":2}\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) = BuildSchemas(["id", "value"]);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        bool firstRow = await reader.MoveNextAsync(default);
        bool secondRow = await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(1);

        // Assert
        firstRow.Should().BeTrue();
        secondRow.Should().BeTrue();
        cell.Presence.Should().Be(CellPresence.Missing);
    }

    [Fact]
    public async Task EvaluateFilters_KeyAbsentAfterPreviousRow_ReturnsFalse()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, "{\"id\":1,\"value\":\"a\"}\n{\"id\":2}\n");
        using RowReader rowReader = new(filePath);
        FilterSpec[] filters = [new(1, ComparisonType.Text, FilterOperator.Equals, "a")];
        (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) = BuildSchemas(["id", "value"], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        bool firstRowMatches = reader.EvaluateFilters();
        await reader.MoveNextAsync(default);
        bool secondRowMatches = reader.EvaluateFilters();

        // Assert
        firstRowMatches.Should().BeTrue();
        secondRowMatches.Should().BeFalse();
    }

    [Fact]
    public async Task GetCellData_KeyOrderDiffersBetweenRows_ReturnsValuesByName()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, "{\"id\":1,\"value\":\"a\"}\n{\"value\":\"b\",\"id\":2}\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema) = BuildSchemas(["id", "value"]);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());

        // Act
        List<string> rows = await DrainRowsAsync(reader);

        // Assert
        rows.Should().Equal(["1|a", "2|b"]);
    }

    [Fact]
    public async Task GetCellData_EscapedKey_MatchesColumnName()
    {
        // Arrange — the property name is \u-escaped in the source.
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"\u0076alue":1}""");
        using RowReader rowReader = new(filePath);
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "1")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        bool filterResult = reader.EvaluateFilters();
        CellData cell = reader.GetCellData(0);

        // Assert
        filterResult.Should().BeTrue();
        cell.Presence.Should().Be(CellPresence.Value);
        cell.Value.ToString().Should().Be("1");
    }

    // Filters address input columns by index, even when that column is projected out.
    [Theory]
    [InlineData("""{"id":1,"status":"ok"}""", true)]
    [InlineData("""{"id":1,"status":"ng"}""", false)]
    public async Task EvaluateFilters_ColumnNotInOutput_FiltersByInputColumn(string line, bool expected)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, line + "\n");
        using RowReader rowReader = new(filePath);
        string[] inputColumnNames = ["id", "status"];
        FilterSpec[] filters = [new(1, ComparisonType.Text, FilterOperator.Equals, "ok")];
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("id", "id")], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public async Task GetCellData_RenamedAndRemovedColumns_ReadsBySourceName()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"a":1,"b":2,"c":3}""");
        using RowReader rowReader = new(filePath);
        string[] inputColumnNames = ["a", "b", "c"];
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("c", "renamed"), new BatchOutputColumn("a", "a")], []);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act — each cell's text is consumed before the next call reuses the buffer.
        string renamed = reader.GetCellData(0).Value.ToString();
        string kept = reader.GetCellData(1).Value.ToString();

        // Assert
        renamed.Should().Be("3");
        kept.Should().Be("1");
    }

    [Fact]
    public void Constructor_SourceNameNotInInputColumns_ThrowsUnreachableException()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"a":1,"z":2}""");
        using RowReader rowReader = new(filePath);
        string[] inputColumnNames = ["a"];
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("z", "z")], []);

        // Act
        Action act = () => _ = new BareJsonLinesRecordReader(rowReader, inputColumnNames, outputSchema, new IssueCollector());

        // Assert
        act.Should().Throw<UnreachableException>().WithMessage("*'z'*");
    }

    [Fact]
    public async Task EvaluateFilters_NegativeSourceColumnIndex_IgnoresFilter()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, """{"value":1}""");
        using RowReader rowReader = new(filePath);
        FilterSpec[] filters = [new(-1, ComparisonType.Text, FilterOperator.Equals, "anything")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().BeTrue();
    }

    [Theory]
    [InlineData("""{"o":{"value":1}}""", CellPresence.Missing, "")]
    [InlineData("""{"o":[{"value":1}],"value":2}""", CellPresence.Value, "2")]
    public async Task GetCellData_NestedKeyWithColumnName_IsNotPickedUp(string line, CellPresence presence, string text)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, line + "\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(0);

        // Assert
        cell.Presence.Should().Be(presence);
        cell.Value.ToString().Should().Be(text);
    }

    // An empty-string value is a real value; only an absent key is Missing.
    [Theory]
    [InlineData("""{"value":""}""", CellPresence.Value, "")]
    [InlineData("{}", CellPresence.Missing, "")]
    public async Task GetCellData_EmptyString_IsDistinguishedFromMissingKey(string line, CellPresence presence, string text)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, line + "\n");
        using RowReader rowReader = new(filePath);
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas();
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        CellData cell = reader.GetCellData(0);

        // Assert
        cell.Presence.Should().Be(presence);
        cell.Value.ToString().Should().Be(text);
    }

    // An Equals "" filter matches an empty-string value but not a missing key.
    [Theory]
    [InlineData("""{"value":""}""", true)]
    [InlineData("{}", false)]
    public async Task EvaluateFilters_EmptyStringFilter_DoesNotMatchMissingKey(string line, bool expected)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        string filePath = tempFile.Path;
        File.WriteAllText(filePath, line + "\n");
        using RowReader rowReader = new(filePath);
        FilterSpec[] filters = [new(0, ComparisonType.Text, FilterOperator.Equals, "")];
        (IReadOnlyList<string>? inputColumnNames, BatchOutputSchema? outputSchema) = BuildSchemas([ColumnName], filters);
        using BareJsonLinesRecordReader reader = new(rowReader, inputColumnNames, outputSchema, new IssueCollector());
        await reader.MoveNextAsync(default);

        // Act
        bool result = reader.EvaluateFilters();

        // Assert
        result.Should().Be(expected);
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

    private static async Task<List<string>> DrainValuesAsync(BareJsonLinesRecordReader reader)
    {
        List<string> values = [];
        while (await reader.MoveNextAsync(default))
        {
            values.Add(reader.GetCellData(0).Value.ToString());
        }

        return values;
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

    [Theory]
    [InlineData("", RowIssue.BlankOrInvalidJsonReason)]
    [InlineData("   ", RowIssue.BlankOrInvalidJsonReason)]
    [InlineData("{\"id\":", RowIssue.BlankOrInvalidJsonReason)]
    [InlineData("{\"id\":1} x", RowIssue.BlankOrInvalidJsonReason)]
    [InlineData("[1,2", RowIssue.BlankOrInvalidJsonReason)]
    [InlineData("[1,2]", RowIssue.NotJsonObjectReason)]
    [InlineData("123", RowIssue.NotJsonObjectReason)]
    public async Task MoveNextAsync_UnusableLine_RecordsItWithItsReason(string line, string reason)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        File.WriteAllText(tempFile.Path, $"{{\"id\":1}}\n{line}\n{{\"id\":2}}\n");
        using RowReader rowReader = new(tempFile.Path);
        IssueCollector collector = new();
        using BareJsonLinesRecordReader reader = new(
            rowReader, ["id"], new BatchOutputSchema([new BatchOutputColumn("id", "id")], []), collector);

        // Act
        await reader.MoveNextAsync(default);
        await reader.MoveNextAsync(default);
        string secondId = reader.CurrentId;

        // Assert
        secondId.Should().Be("Line 3");
        collector.Issues.Should().Equal(new RowIssue("Line 2", reason));
    }

    [Fact]
    public async Task MoveNextAsync_InvalidUtf8Line_RecordsItAsNotValidJson()
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        File.WriteAllBytes(tempFile.Path, [.. "{\"id\":\""u8, 0xFF, .. "\"}\n"u8]);
        using RowReader rowReader = new(tempFile.Path);
        IssueCollector collector = new();
        using BareJsonLinesRecordReader reader = new(
            rowReader, ["id"], new BatchOutputSchema([new BatchOutputColumn("id", "id")], []), collector);

        // Act
        bool hasRow = await reader.MoveNextAsync(default);

        // Assert
        hasRow.Should().BeFalse();
        collector.Issues.Should().Equal(new RowIssue("Line 1", RowIssue.BlankOrInvalidJsonReason));
    }

    [Theory]
    [InlineData("{\"id\":1}\n", 0)]
    [InlineData("{\"id\":1}\r\n", 0)]
    [InlineData("{\"id\":1}\r\n\r\n", 1)]
    public async Task MoveNextAsync_AtEndOfFile_CountsOnlyRealBlankLines(string content, int expectedSkipped)
    {
        // Arrange
        using TempFile tempFile = TempFile.CreateEmpty(".tmp");
        File.WriteAllText(tempFile.Path, content);
        using RowReader rowReader = new(tempFile.Path);
        IssueCollector collector = new();
        using BareJsonLinesRecordReader reader = new(
            rowReader, ["id"], new BatchOutputSchema([new BatchOutputColumn("id", "id")], []), collector);

        // Act
        await reader.MoveNextAsync(default);
        await reader.MoveNextAsync(default);

        // Assert
        collector.SkippedRowCount.Should().Be(expectedSkipped);
    }
}

using AwesomeAssertions;
using Refedle.App.Cli.Commands.Apply;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Types;

namespace Refedle.Tests.App.Cli.Commands.Apply;

public sealed class ColumnNameResolverTests : IDisposable
{
    private readonly string _testDir;

    public ColumnNameResolverTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(_testDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            Directory.Delete(_testDir, recursive: true);
        }
    }

    [Fact]
    public async Task ResolveColumnNames_WithCsvInput_ReturnsHeaderColumnNames()
    {
        // Arrange
        string inputFile = CreateTestFile("input.csv", "name,age\nAlice,30");

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(DataFormat.Csv, inputFile, drillDownKeyPath: null, CancellationToken.None);

        // Assert
        namesResult.IsSuccess.Should().BeTrue();
        namesResult.Value.Should().Equal(["name", "age"]);
    }

    [Fact]
    public async Task ResolveColumnNames_WithCsvInputAndTwoBlankHeaderCells_ReturnsGeneratedNames()
    {
        // Arrange
        string inputFile = CreateTestFile("input.csv", ",,a\n1,2,3");

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(DataFormat.Csv, inputFile, drillDownKeyPath: null, CancellationToken.None);

        // Assert
        namesResult.IsSuccess.Should().BeTrue();
        namesResult.Value.Should().Equal(["Column1", "Column2", "a"]);
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonLinesSpanningMultipleBatches_IncludesColumnsFromEveryBatch()
    {
        // Arrange — 1001 rows spans two batches (BatchSize = 1000); "b" only appears in the second.
        IEnumerable<string> lines = Enumerable.Range(0, 1000).Select(_ => """{"a":1}""").Append("""{"a":1,"b":2}""");
        string inputFile = CreateTestFile("input.jsonl", $"{string.Join("\n", lines)}\n");

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(DataFormat.JsonLines, inputFile, drillDownKeyPath: null, CancellationToken.None);

        // Assert
        namesResult.IsSuccess.Should().BeTrue();
        namesResult.Value.Should().Equal(["a", "b"]);
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonLinesColumnBeyondInitialScanCap_IncludesColumn()
    {
        // Arrange — "late" first appears at row 201, beyond the old 200-row initial-scan cap.
        IEnumerable<string> lines = Enumerable.Range(0, 200).Select(_ => """{"a":1}""").Append("""{"a":1,"late":2}""");
        string inputFile = CreateTestFile("input.jsonl", $"{string.Join("\n", lines)}\n");

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(DataFormat.JsonLines, inputFile, drillDownKeyPath: null, CancellationToken.None);

        // Assert
        namesResult.IsSuccess.Should().BeTrue();
        namesResult.Value.Should().Equal(["a", "late"]);
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonLinesBomAndBlankLines_ReturnsNamesInFirstAppearanceOrder()
    {
        // Arrange — a UTF-8 BOM plus blank and whitespace-only lines must not break the scan.
        string inputFile = Path.Combine(_testDir, "input.jsonl");
        File.WriteAllBytes(
            inputFile,
            [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("{\"a\":1}\n\n   \n{\"b\":2,\"a\":3}\n")]);

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonLines, inputFile, drillDownKeyPath: null, CancellationToken.None);

        // Assert
        namesResult.IsSuccess.Should().BeTrue();
        namesResult.Value.Should().Equal(["a", "b"]);
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonLinesSpanningMultipleBatches_ReturnsAllColumnsInFirstAppearanceOrder()
    {
        // Arrange — 1,500 lines span two batches; "b" and "c" first appear in the second batch.
        // Line 1,200 adds "b" and line 1,400 adds "c" while other lines only carry "a".
        IEnumerable<string> lines = Enumerable.Range(0, 1_200).Select(_ => """{"a":1}""")
            .Append("""{"a":1,"b":2}""")
            .Concat(Enumerable.Range(0, 199).Select(_ => """{"a":1}"""))
            .Append("""{"c":3,"a":1}""")
            .Concat(Enumerable.Range(0, 99).Select(_ => """{"a":1}"""));
        string inputFile = CreateTestFile("input.jsonl", $"{string.Join("\n", lines)}\n");

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonLines, inputFile, drillDownKeyPath: null, CancellationToken.None);

        // Assert
        namesResult.IsSuccess.Should().BeTrue();
        namesResult.Value.Should().Equal(["a", "b", "c"]);
    }

    [Fact]
    public async Task ResolveColumnNames_WithCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange
        string inputFile = CreateTestFile("input.jsonl", """{"a":1}""");
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act
        Func<Task<Result<IReadOnlyList<string>>>> act = () => ColumnNameResolver.ResolveColumnNamesAsync(DataFormat.JsonLines, inputFile, drillDownKeyPath: null, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonLinesBomOnlyFileAndCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange — a BOM-only file yields no rows, but the token is checked before that conclusion.
        string inputFile = Path.Combine(_testDir, "empty-bom.jsonl");
        File.WriteAllBytes(inputFile, [0xEF, 0xBB, 0xBF]);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act
        Func<Task<Result<IReadOnlyList<string>>>> act = () => ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonLines, inputFile, drillDownKeyPath: null, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonLinesDrillDownBomOnlyFileAndCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange — a BOM-only file yields no rows, but the token is checked before that conclusion.
        string inputFile = Path.Combine(_testDir, "empty-bom.jsonl");
        File.WriteAllBytes(inputFile, [0xEF, 0xBB, 0xBF]);
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act
        Func<Task<Result<IReadOnlyList<string>>>> act = () => ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonLines, inputFile, drillDownKeyPath: keyPath, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ResolveColumnNames_WithEmptyJsonArrayAndCancelledToken_ThrowsOperationCanceledException()
    {
        // Arrange — an empty root array yields no rows, but the token is checked before that conclusion.
        string inputFile = CreateTestFile("empty.json", "[]");
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];
        using CancellationTokenSource cts = new();
        cts.Cancel();

        // Act
        Func<Task<Result<IReadOnlyList<string>>>> act = () => ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonArray, inputFile, drillDownKeyPath: keyPath, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ResolveColumnNames_WithUnsupportedFormat_ThrowsNotSupportedException()
    {
        // Arrange — an enum value outside the DataFormat range: every real format is now handled.
        string inputFile = CreateTestFile("input.csv", "name,age\nAlice,30");

        // Act
        Func<Task<Result<IReadOnlyList<string>>>> act = () => ColumnNameResolver.ResolveColumnNamesAsync((DataFormat)999, inputFile, drillDownKeyPath: null, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*999*");
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonLinesAndKeyPath_ReturnsFullAggregationColumnNames()
    {
        // Arrange — the KeyPath is traversed for every line; the column set is the union of leaves.
        string[] lines =
        [
            """{"orders":[{"id":1,"item":"a"}]}""",
            """{"orders":[{"id":2,"note":"x"}]}""",
        ];
        string inputFile = CreateTestFile("input.jsonl", $"{string.Join("\n", lines)}\n");
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonLines, inputFile, drillDownKeyPath: keyPath, CancellationToken.None);

        // Assert
        namesResult.IsSuccess.Should().BeTrue();
        namesResult.Value.Should().Equal(["id", "item", "note"]);
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonLinesAndKeyPathMatchingNothing_PropagatesScanFailure()
    {
        // Arrange — the DrillDown path is absent from every line.
        string inputFile = CreateTestFile("input.jsonl", "{\"other\":1}\n{\"other\":2}\n");
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonLines, inputFile, drillDownKeyPath: keyPath, CancellationToken.None);

        // Assert
        namesResult.IsFailure.Should().BeTrue();
        namesResult.Error.Should().Be("No matching records found.");
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonArrayAndKeyPath_ReturnsDrilledDownColumnNames()
    {
        // Arrange — the union of every record's drilled-down child keys, in first-seen order.
        string inputFile = CreateTestFile(
            "input.json",
            """[{"orders":[{"id":1,"item":"a"},{"id":2}]},{"orders":[{"id":3,"note":"x"}]}]""");
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonArray, inputFile, drillDownKeyPath: keyPath, CancellationToken.None);

        // Assert
        namesResult.IsSuccess.Should().BeTrue();
        namesResult.Value.Should().Equal(["id", "item", "note"]);
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonArrayAndNullKeyPath_ThrowsInvalidOperationException()
    {
        // Arrange — null cannot reach this branch: DrillDownRecipeValidator rejects it upstream.
        string inputFile = CreateTestFile("input.json", """[{"orders":[{"id":1}]}]""");

        // Act
        Func<Task<Result<IReadOnlyList<string>>>> act = () => ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonArray, inputFile, drillDownKeyPath: null, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonArrayAndEmptyKeyPath_ReturnsWholeRecordColumnNames()
    {
        // Arrange — an empty path is a valid scope: each top-level record is itself the leaf.
        string inputFile = CreateTestFile("input.json", """[{"a":1,"b":2},{"a":3}]""");

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonArray, inputFile, drillDownKeyPath: [], CancellationToken.None);

        // Assert
        namesResult.IsSuccess.Should().BeTrue();
        namesResult.Value.Should().Equal(["a", "b"]);
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonArrayAndPathAbsentInEveryRecord_PropagatesScanFailure()
    {
        // Arrange — the path matches nothing, so the scan reports no rows.
        string inputFile = CreateTestFile("input.json", """[{"other":1},{"other":2}]""");
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonArray, inputFile, drillDownKeyPath: keyPath, CancellationToken.None);

        // Assert
        namesResult.IsFailure.Should().BeTrue();
        namesResult.Error.Should().Be("No matching records found.");
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonObjectAndUtf8Bom_ReturnsDrilledDownColumnNames()
    {
        // Arrange — a UTF-8 BOM at the start of the file must not break KeyPath resolution.
        string inputFile = Path.Combine(_testDir, "input.json");
        File.WriteAllBytes(
            inputFile,
            [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("""{"orders":[{"id":1,"item":"a"},{"id":2}]}""")]);
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonObject, inputFile, drillDownKeyPath: keyPath, CancellationToken.None);

        // Assert
        namesResult.IsSuccess.Should().BeTrue();
        namesResult.Value.Should().Equal(["id", "item"]);
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonObjectAndKeyPath_ReturnsDrilledDownColumnNames()
    {
        // Arrange — the union of the child objects' keys, in first-seen order.
        string inputFile = CreateTestFile("input.json", """{"orders":[{"id":1,"item":"a"},{"id":2}]}""");
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonObject, inputFile, drillDownKeyPath: keyPath, CancellationToken.None);

        // Assert
        namesResult.IsSuccess.Should().BeTrue();
        namesResult.Value.Should().Equal(["id", "item"]);
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonObjectAndNullKeyPath_ReturnsFailure()
    {
        // Arrange — null is rejected with the TUI's empty-path message.
        string inputFile = CreateTestFile("input.json", """{"orders":[{"id":1}]}""");

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonObject, inputFile, drillDownKeyPath: null, CancellationToken.None);

        // Assert
        namesResult.IsFailure.Should().BeTrue();
        namesResult.Error.Should().Be("This recipe's DrillDown path is empty, which is not valid for a JSON Object file.");
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonObjectAndEmptyKeyPath_ReturnsFailure()
    {
        // Arrange — present-but-empty is rejected with the same message as null (TUI parity).
        string inputFile = CreateTestFile("input.json", """{"orders":[{"id":1}]}""");

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonObject, inputFile, drillDownKeyPath: [], CancellationToken.None);

        // Assert
        namesResult.IsFailure.Should().BeTrue();
        namesResult.Error.Should().Be("This recipe's DrillDown path is empty, which is not valid for a JSON Object file.");
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonObjectAndUnresolvableKeyPath_ReturnsFailure()
    {
        // Arrange
        string inputFile = CreateTestFile("input.json", """{"orders":[{"id":1}]}""");
        KeyPathSegment[] keyPath = [new("missing", KeyPathSegmentKind.Key)];

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonObject, inputFile, drillDownKeyPath: keyPath, CancellationToken.None);

        // Assert
        namesResult.IsFailure.Should().BeTrue();
        namesResult.Error.Should().Contain("\"missing\" was not found");
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonObjectResolvingToNonArrayNode_ReturnsFailure()
    {
        // Arrange — the KeyPath resolves, but to an object rather than an array of rows.
        string inputFile = CreateTestFile("input.json", """{"meta":{"version":1}}""");
        KeyPathSegment[] keyPath = [new("meta", KeyPathSegmentKind.Key)];

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonObject, inputFile, drillDownKeyPath: keyPath, CancellationToken.None);

        // Assert
        namesResult.IsFailure.Should().BeTrue();
        namesResult.Error.Should().Be("Node is not a JSON Array.");
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonObjectResolvingToEmptyArray_ReturnsFailure()
    {
        // Arrange
        string inputFile = CreateTestFile("input.json", """{"orders":[]}""");
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonObject, inputFile, drillDownKeyPath: keyPath, CancellationToken.None);

        // Assert
        namesResult.IsFailure.Should().BeTrue();
        namesResult.Error.Should().Be("Array is empty.");
    }

    [Fact]
    public async Task ResolveColumnNames_WithJsonObjectResolvingToKeylessChildren_ReturnsFailure()
    {
        // Arrange
        string inputFile = CreateTestFile("input.json", """{"orders":[{},{}]}""");
        KeyPathSegment[] keyPath = [new("orders", KeyPathSegmentKind.Key)];

        // Act
        Result<IReadOnlyList<string>> namesResult = await ColumnNameResolver.ResolveColumnNamesAsync(
            DataFormat.JsonObject, inputFile, drillDownKeyPath: keyPath, CancellationToken.None);

        // Assert
        namesResult.IsFailure.Should().BeTrue();
        namesResult.Error.Should().Be("All child objects have no keys");
    }

    private string CreateTestFile(string fileName, string content)
    {
        string filePath = Path.Combine(_testDir, fileName);
        File.WriteAllText(filePath, content);
        return filePath;
    }
}

---
paths:
  - "tests/**/*.cs"
---

# Testing

Shared conventions for all test projects. Project-specific rules live in
[unit-testing.md](unit-testing.md) (`tests/Refedle.Tests`) and
[e2e-testing.md](e2e-testing.md) (`tests/Refedle.E2ETests`).
The TUI tests are also organized into layers: see [tui-test-layers.md](tui-test-layers.md) and [tui-test-helpers.md](tui-test-helpers.md).

## Framework
- Use **xUnit** as the primary testing framework

## Naming Conventions

### Test Class Names
- **Pattern**: `[ClassName]Tests` (sealed class)
- **Partial Classes**: For large test classes, split by method group using partial files (the class name and the test names stay the same)
  - `CsvDataRowIndexerTests.cs` (base)
  - `CsvDataRowIndexerTests.BuildIndex.cs` (method-specific)

### Test Method Names
- **Pattern**: `[MethodName]_[Scenario/Condition]_[ExpectedBehavior]`
- Examples:
  - `Constructor_WithNullFilePath_ThrowsArgumentException`
  - `BuildIndex_WithSimpleCsv_IndexesAllRows`
  - `Detect_JsonArray_ReturnsJsonArray`

## AAA Pattern (Arrange-Act-Assert)
- **MANDATORY**: All tests must follow the AAA pattern with explicit comments
- Always include `// Arrange`, `// Act`, `// Assert` comments, in this order
  - MA0240 checks this by searching the text of the whole method, so marker text inside a string literal or another comment also counts. Check for such cases in review
  - Keep `// Arrange` even when there is nothing to arrange
  - Do not combine markers (e.g., `// Act & Assert`); split them into separate comments. When testing for an exception, put the call in a delegate under `// Act` and assert on it under `// Assert`
  - A description may follow a marker (e.g., `// Act — the load fails after the switch`)
- Keep each section focused and concise
- Example:
  ```csharp
  [Fact]
  public void BuildIndex_WithSimpleCsv_IndexesAllRows()
  {
      // Arrange
      var content = "header1,header2\nvalue1,value2\nvalue3,value4";
      File.WriteAllText(_testFilePath, content);
      var indexer = new CsvDataRowIndexer(_testFilePath);

      // Act
      indexer.BuildIndex();

      // Assert
      indexer.TotalRows.Should().Be(2);
  }
  ```

## Resource Cleanup
- When tests create external resources (files, streams, connections, etc.), ensure they are properly cleaned up after the test completes
- For temp files in the TUI unit and integration tests, use the helpers described in [tui-test-helpers.md](tui-test-helpers.md#temp-files)
- Do not use `Path.GetTempFileName()`: it creates a `.tmp` file that is easily left behind. Use
  `TempFile` / `TempFileCollection` from `Refedle.TestHelpers.IO`, or `TestDirectory` in the E2E tests

## No Test-Only Code in Production
- Do NOT add hooks, seams, or static mutable state to production code for the sake of tests. Inject an interface and use a test double instead
- See [csharp-standards.md](csharp-standards.md#no-test-only-code-in-production-strict)

## Avoid Logic in Tests
- **Do NOT use control flow statements** (`if`, `else`, `while`, `do`, `for`, `foreach`, `switch`) or the
  conditional operator (`?:`) inside test methods, including the lambdas and local functions in them; MA0240 enforces this
- Build test data without branching (e.g., pick values from an array by index)
- When reading state needs a branch (e.g., the text of a view only if it has the expected type), move it into a helper method
- Tests should be deterministic and straightforward with no branching logic
- If you need to test multiple conditions, use `[Theory]` with `[InlineData]` instead
- Reference: [Microsoft - Avoid logic in tests](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-best-practices#avoid-logic-in-unit-tests)

## Parameterized Tests
- When testing multiple similar cases, use `[Theory]` with `[InlineData]` instead of writing separate test methods
- Example:
  ```csharp
  [Theory]
  [InlineData(ColumnType.WholeNumber, ColumnType.Text, ColumnType.Text)]
  [InlineData(ColumnType.FloatingPoint, ColumnType.Text, ColumnType.Text)]
  [InlineData(ColumnType.Boolean, ColumnType.WholeNumber, ColumnType.Text)]
  public void UpdateColumnType_VariousConversions_UpdatesCorrectly(
      ColumnType initialType,
      ColumnType newType,
      ColumnType expectedType)
  ```

## Null-Forgiving Operator (`!`) in Tests
- **ALLOWED ONLY** on the `null` literal (`null!`), and only when explicitly testing validation logic that requires null inputs
- Primary use case: passing `null!` to verify `ArgumentNullException` or similar null-checking behavior
- Pass `null!` directly as a named argument (`parameterName: null!`), or assign it directly in an object initializer; do not store it in a local or field first
- Example:
  ```csharp
  Action act = () => StringUtility.QuoteString(value: null!);
  act.Should().Throw<ArgumentNullException>();
  ```
- When a theory needs `null` together with other values, put `null!` in its `TheoryData` (`[MemberData]`) instead of applying `!` to the parameter. Example:
  ```csharp
  public static TheoryData<string> NullOrEmptyPaths => [null!, ""];

  [Theory]
  [MemberData(nameof(NullOrEmptyPaths))]
  public void DetectInputFile_WithNullOrEmptyPath_ReturnsFailure(string path)
  ```
- To get a non-null value whose type you expect, use `Should().BeOfType<T>().Subject` instead of `!`
- Do NOT use `!` to work around test setup issues or lazy test data initialization
- If you need nullable values in tests for non-validation scenarios, use proper nullable types instead
- MA0240 rejects `!` on anything but `null` everywhere in tests, and unnamed `null!` arguments inside test methods. Outside test methods (e.g., helpers), passing by name is checked in review

## Assertions
- Use **AwesomeAssertions** for all assertions
- Provides more readable and expressive assertions
- Example: `result.Should().Be(expected);`
- Do not use xUnit `Assert.*` anywhere under `tests/`, including `Refedle.TestHelpers`; MA0240 enforces this

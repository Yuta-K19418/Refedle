using AwesomeAssertions;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Types;
using static Refedle.Tests.App.Tui.UI.TestSchemas;

namespace Refedle.Tests.App.Tui.UI.Views;

public sealed class TransformedSchemaBuilderTests
{
    [Theory]
    [InlineData(ColumnType.Text, ComparisonType.Number, FilterOperator.GreaterThan, "20")]
    [InlineData(ColumnType.Text, ComparisonType.Timestamp, FilterOperator.GreaterThan, "2024-06-15")]
    [InlineData(ColumnType.WholeNumber, ComparisonType.Text, FilterOperator.Equals, "20")]
    [InlineData(ColumnType.Timestamp, ComparisonType.Number, FilterOperator.GreaterThan, "20")]
    public void Build_FilterOnColumnOfAnyType_SpecCarriesActionComparisonType(
        ColumnType columnType, ComparisonType comparisonType, FilterOperator op, string value)
    {
        // Arrange — the schema column type and the filter's comparison type are independent
        TableSchema schema = MakeCsvSchema(("v", columnType));
        IReadOnlyList<IMorphAction> actions =
        [
            FilterAction.Create("v", op, comparisonType, value).Value,
        ];

        // Act
        IReadOnlyList<FilterSpec> filterSpecs = TransformedSchemaBuilder.Build(schema, actions).filterSpecs;

        // Assert
        filterSpecs.Should().Equal(new FilterSpec(0, comparisonType, op, value));
    }

    [Fact]
    public void Build_FilterAfterCast_SpecKeepsActionComparisonType()
    {
        // Arrange — a preceding cast changes the column type, not the spec's comparison type
        TableSchema schema = MakeCsvSchema(("v", ColumnType.WholeNumber));
        IReadOnlyList<IMorphAction> actions =
        [
            new CastColumnAction { ColumnName = "v", TargetType = ColumnType.Text },
            FilterAction.Create("v", FilterOperator.GreaterThan, ComparisonType.Number, "20").Value,
        ];

        // Act
        IReadOnlyList<FilterSpec> filterSpecs = TransformedSchemaBuilder.Build(schema, actions).filterSpecs;

        // Assert
        filterSpecs.Should().Equal(new FilterSpec(0, ComparisonType.Number, FilterOperator.GreaterThan, "20"));
    }

    [Fact]
    public void Build_FilterAfterFill_SpecKeepsActionComparisonType()
    {
        // Arrange — a preceding fill changes the column type, not the spec's comparison type
        TableSchema schema = MakeCsvSchema(("v", ColumnType.WholeNumber));
        IReadOnlyList<IMorphAction> actions =
        [
            new FillColumnAction { ColumnName = "v", Value = "abc" },
            FilterAction.Create("v", FilterOperator.GreaterThan, ComparisonType.Number, "20").Value,
        ];

        // Act
        IReadOnlyList<FilterSpec> filterSpecs = TransformedSchemaBuilder.Build(schema, actions).filterSpecs;

        // Assert
        filterSpecs.Should().Equal(new FilterSpec(0, ComparisonType.Number, FilterOperator.GreaterThan, "20"));
    }

    [Fact]
    public void Build_SchemasDifferingOnlyInColumnTypes_ProducesSameFilterSpecs()
    {
        // Arrange — schemas before and after a refinement step differ only in column types
        TableSchema schemaA = MakeCsvSchema(("a", ColumnType.Text), ("b", ColumnType.Text));
        TableSchema schemaB = MakeCsvSchema(("a", ColumnType.WholeNumber), ("b", ColumnType.Timestamp));
        IReadOnlyList<IMorphAction> actions =
        [
            FilterAction.Create("a", FilterOperator.GreaterThan, ComparisonType.Number, "20").Value,
            FilterAction.Create("b", FilterOperator.LessThan, ComparisonType.Timestamp, "2024-06-15").Value,
        ];

        // Act
        IReadOnlyList<FilterSpec> specsA = TransformedSchemaBuilder.Build(schemaA, actions).filterSpecs;
        IReadOnlyList<FilterSpec> specsB = TransformedSchemaBuilder.Build(schemaB, actions).filterSpecs;

        // Assert — the specs depend only on the actions, so both schemas resolve the same specs
        specsA.Should().Equal(
            new FilterSpec(0, ComparisonType.Number, FilterOperator.GreaterThan, "20"),
            new FilterSpec(1, ComparisonType.Timestamp, FilterOperator.LessThan, "2024-06-15"));
        specsB.Should().Equal(specsA);
    }

    [Fact]
    public void Build_WithRenameAndDelete_ProducesSameFilterSpecsAsActionApplier()
    {
        // Arrange — rename and delete shift column resolution, so both pipelines must agree
        TableSchema schema = MakeCsvSchema(
            ("a", ColumnType.Text),
            ("b", ColumnType.WholeNumber),
            ("c", ColumnType.Text)
        );
        IReadOnlyList<IMorphAction> actions =
        [
            new RenameColumnAction { OldName = "a", NewName = "x" },
            // Targets the pre-rename name, so it is skipped
            FilterAction.Create("a", FilterOperator.Equals, ComparisonType.Text, "old").Value,
            FilterAction.Create("x", FilterOperator.GreaterThan, ComparisonType.Number, "1").Value,
            new DeleteColumnAction { ColumnName = "b" },
            // Targets a deleted column, so it is skipped
            FilterAction.Create("b", FilterOperator.Equals, ComparisonType.Text, "deleted").Value,
            new CastColumnAction { ColumnName = "c", TargetType = ColumnType.WholeNumber },
            FilterAction.Create("c", FilterOperator.GreaterThan, ComparisonType.Timestamp, "2024-06-15").Value,
        ];

        // Act
        IReadOnlyList<FilterSpec> tuiSpecs = TransformedSchemaBuilder.Build(schema, actions).filterSpecs;
        Result<BatchOutputSchema> result = ActionApplier.BuildOutputSchema(["a", "b", "c"], actions);

        // Assert — the TUI and the batch pipeline resolve identical specs
        tuiSpecs.Should().Equal(
            new FilterSpec(0, ComparisonType.Number, FilterOperator.GreaterThan, "1"),
            new FilterSpec(2, ComparisonType.Timestamp, FilterOperator.GreaterThan, "2024-06-15"));
        result.IsSuccess.Should().BeTrue();
        result.Value.Filters.Should().Equal(tuiSpecs);
    }
}

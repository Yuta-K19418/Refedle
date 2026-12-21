using System.Text;
using AwesomeAssertions;
using Refedle.Engine;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Models;
using Refedle.Engine.Types;

namespace Refedle.Tests.Engine.IO.JsonLines;

public sealed partial class SchemaScannerTests
{
    [Fact]
    public void RefineSchema_NewEmptyAndWhitespaceKeysInLine_AddsNullableColumnsNamedAfterTheKeys()
    {
        // Arrange
        TableSchema initialSchema = new()
        {
            Columns =
            [
                new ColumnSchema
                {
                    Name = "a",
                    Type = ColumnType.WholeNumber,
                    IsNullable = false,
                    ColumnIndex = 0,
                },
            ],
            SourceFormat = DataFormat.JsonLines,
        };
        JsonRawBytes line = Line("{\"a\": 1, \"\": 2, \" \": \"x\"}");

        // Act
        Result<TableSchema> result = SchemaScanner.RefineSchema(initialSchema, line.Span);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Columns.Should().HaveCount(3);
        AssertColumn(result.Value, 0, "a", ColumnType.WholeNumber, false);
        AssertColumn(result.Value, 1, "", ColumnType.WholeNumber, true);
        AssertColumn(result.Value, 2, " ", ColumnType.Text, true);
        result.Value.Columns.Select(c => c.ColumnIndex).Should().Equal(0, 1, 2);
    }

    [Fact]
    public void RefineSchema_ExistingEmptyAndWhitespaceColumns_UpdatesTheirTypeAndNullability()
    {
        // Arrange
        TableSchema initialSchema = SchemaScanner.ScanSchema([Line("{\"\": 1, \" \": 2}")]).Value;
        JsonRawBytes line = Line("{\"\": 1.5}");

        // Act
        Result<TableSchema> result = SchemaScanner.RefineSchema(initialSchema, line.Span);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Columns.Should().HaveCount(2);
        AssertColumn(result.Value, 0, "", ColumnType.FloatingPoint, false);
        AssertColumn(result.Value, 1, " ", ColumnType.WholeNumber, true);
    }

    [Fact]
    public void RefineSchema_NewKeyInLine_AddsNullableColumn()
    {
        // Arrange
        TableSchema initialSchema = new()
        {
            Columns =
            [
                new ColumnSchema
                {
                    Name = "a",
                    Type = ColumnType.WholeNumber,
                    IsNullable = false,
                    ColumnIndex = 0,
                },
            ],
            SourceFormat = DataFormat.JsonLines,
        };
        JsonRawBytes line = Line("{\"a\": 1, \"b\": \"new\"}");

        // Act
        Result<TableSchema> result = SchemaScanner.RefineSchema(initialSchema, line.Span);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Columns.Should().HaveCount(2);
        AssertColumn(result.Value, 0, "a", ColumnType.WholeNumber, false);
        AssertColumn(result.Value, 1, "b", ColumnType.Text, true);
    }

    [Fact]
    public void RefineSchema_ExistingColumnAbsentInLine_MarksNullable()
    {
        // Arrange
        TableSchema initialSchema = new()
        {
            Columns =
            [
                new ColumnSchema
                {
                    Name = "a",
                    Type = ColumnType.WholeNumber,
                    IsNullable = false,
                    ColumnIndex = 0,
                },
            ],
            SourceFormat = DataFormat.JsonLines,
        };
        JsonRawBytes line = Line("{}"); // 'a' is missing

        // Act
        Result<TableSchema> result = SchemaScanner.RefineSchema(initialSchema, line.Span);

        // Assert
        result.IsSuccess.Should().BeTrue();
        AssertColumn(result.Value, 0, "a", ColumnType.WholeNumber, true);
    }

    [Fact]
    public void RefineSchema_TypeConflict_ResolvesViaColumnTypeResolver()
    {
        // Arrange
        TableSchema initialSchema = new()
        {
            Columns =
            [
                new ColumnSchema
                {
                    Name = "a",
                    Type = ColumnType.WholeNumber,
                    IsNullable = false,
                    ColumnIndex = 0,
                },
            ],
            SourceFormat = DataFormat.JsonLines,
        };
        JsonRawBytes line = Line("{\"a\": 1.5}"); // Conflict: WholeNumber vs FloatingPoint

        // Act
        Result<TableSchema> result = SchemaScanner.RefineSchema(initialSchema, line.Span);

        // Assert
        result.IsSuccess.Should().BeTrue();
        AssertColumn(result.Value, 0, "a", ColumnType.FloatingPoint, false);
    }

    [Fact]
    public void RefineSchema_MalformedJsonLine_ReturnsOriginalSchemaUnchanged()
    {
        // Arrange
        TableSchema initialSchema = new()
        {
            Columns =
            [
                new ColumnSchema
                {
                    Name = "a",
                    Type = ColumnType.WholeNumber,
                    IsNullable = false,
                    ColumnIndex = 0,
                },
            ],
            SourceFormat = DataFormat.JsonLines,
        };
        JsonRawBytes line = new("malformed"u8.ToArray());

        // Act
        Result<TableSchema> result = SchemaScanner.RefineSchema(initialSchema, line.Span);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeSameAs(initialSchema);
    }

    [Fact]
    public void RefineSchema_EmptySpan_ReturnsOriginalSchemaUnchanged()
    {
        // Arrange
        TableSchema initialSchema = new()
        {
            Columns =
            [
                new ColumnSchema
                {
                    Name = "a",
                    Type = ColumnType.WholeNumber,
                    IsNullable = false,
                    ColumnIndex = 0,
                },
            ],
            SourceFormat = DataFormat.JsonLines,
        };

        // Act
        Result<TableSchema> result = SchemaScanner.RefineSchema(initialSchema, []);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeSameAs(initialSchema);
    }

    [Theory]
    [InlineData("""{"a":"x","b":1} garbage""")]
    [InlineData("""{"b":1,"a":""")]
    [InlineData("[1]")]
    [InlineData("   ")]
    public void RefineSchema_WithInvalidLine_ReturnsOriginalSchemaUnchanged(string invalidLine)
    {
        // Arrange
        TableSchema initialSchema = SchemaScanner.ScanSchema([Line("{\"a\":1}")]).Value;
        JsonRawBytes line = new(Encoding.UTF8.GetBytes(invalidLine));

        // Act
        Result<TableSchema> result = SchemaScanner.RefineSchema(initialSchema, line.Span);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeSameAs(initialSchema);
    }

    [Fact]
    public void RefineSchema_WithInvalidUtf8InLineValue_ReturnsOriginalSchemaUnchanged()
    {
        // Arrange — 0xFF never occurs in UTF-8
        TableSchema initialSchema = SchemaScanner.ScanSchema([Line("{\"a\":1}")]).Value;
        JsonRawBytes line = new([.. "{\"b\":\""u8, 0xFF, .. "\"}"u8]);

        // Act
        Result<TableSchema> result = SchemaScanner.RefineSchema(initialSchema, line.Span);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeSameAs(initialSchema);
    }

    [Fact]
    public void RefineSchema_WithInvalidUtf8InLineKey_ReturnsOriginalSchemaUnchanged()
    {
        // Arrange — 0xFF never occurs in UTF-8
        TableSchema initialSchema = SchemaScanner.ScanSchema([Line("{\"a\":1}")]).Value;
        JsonRawBytes line = new([.. "{\"b"u8, 0xFF, .. "\":1}"u8]);

        // Act
        Result<TableSchema> result = SchemaScanner.RefineSchema(initialSchema, line.Span);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeSameAs(initialSchema);
    }
}

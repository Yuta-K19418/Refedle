using AwesomeAssertions;
using Refedle.App.Cli.IO;

namespace Refedle.Tests.App.Cli.IO;

public sealed class CellEncodingClassifierTests
{
    [Theory]
    [InlineData("007", CellEncoding.Numeric)]
    [InlineData("1,234", CellEncoding.Numeric)]
    [InlineData("1e5", CellEncoding.Numeric)]
    [InlineData("-1,234.5", CellEncoding.Numeric)]
    [InlineData("(5)", CellEncoding.PlainText)]
    [InlineData("(5.5)", CellEncoding.PlainText)]
    [InlineData("5-", CellEncoding.PlainText)]
    [InlineData("¤5", CellEncoding.PlainText)]
    [InlineData("NaN", CellEncoding.PlainText)]
    [InlineData("nan", CellEncoding.PlainText)]
    [InlineData("Infinity", CellEncoding.PlainText)]
    [InlineData("infinity", CellEncoding.PlainText)]
    [InlineData("-Infinity", CellEncoding.PlainText)]
    [InlineData("1e400", CellEncoding.PlainText)]
    [InlineData("-1e400", CellEncoding.PlainText)]
    [InlineData("1.7976931348623157e308", CellEncoding.Numeric)]
    [InlineData("-1.7976931348623157e308", CellEncoding.Numeric)]
    [InlineData("1e-400", CellEncoding.Numeric)]
    [InlineData("9223372036854775808", CellEncoding.Numeric)]
    [InlineData("TRUE", CellEncoding.Boolean)]
    [InlineData("plain text", CellEncoding.PlainText)]
    internal void Classify_VariousText_ReturnsExpectedEncoding(string input, CellEncoding expectedEncoding)
    {
        // Arrange

        // Act
        CellEncoding actual = CellEncodingClassifier.Classify(input);

        // Assert
        actual.Should().Be(expectedEncoding);
    }
}

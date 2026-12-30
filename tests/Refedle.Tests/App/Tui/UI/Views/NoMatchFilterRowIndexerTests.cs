using AwesomeAssertions;
using Refedle.App.Tui.UI.Views;

namespace Refedle.Tests.App.Tui.UI.Views;

public sealed class NoMatchFilterRowIndexerTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void GetSourceRow_AnyFilteredRow_ReturnsMinusOne(int filteredRow)
    {
        // Arrange
        NoMatchFilterRowIndexer indexer = new();

        // Act
        int sourceRow = indexer.GetSourceRow(filteredRow);

        // Assert
        sourceRow.Should().Be(-1);
    }
}

using AwesomeAssertions;
using Refedle.App.Tui;

namespace Refedle.Tests.App.Tui;

public sealed partial class AppStateTests
{
    [Fact]
    public void ShouldKeepErrorView_ErrorViewEnteredAfterCapture_ReturnsTrue()
    {
        // Arrange
        using AppState state = new();
        int shownErrorCountAtRequest = state.ShownErrorCount;
        state.EnterErrorView();

        // Act
        bool result = state.ShouldKeepErrorView(shownErrorCountAtRequest);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void ShouldKeepErrorView_NoErrorViewEnteredAfterCapture_ReturnsFalse()
    {
        // Arrange
        using AppState state = new();
        int shownErrorCountAtRequest = state.ShownErrorCount;

        // Act
        bool result = state.ShouldKeepErrorView(shownErrorCountAtRequest);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void ShouldKeepErrorView_CapturedWhileErrorViewIsShown_ReturnsFalse()
    {
        // Arrange
        using AppState state = new();
        state.EnterErrorView();
        int shownErrorCountAtRequest = state.ShownErrorCount;

        // Act
        bool result = state.ShouldKeepErrorView(shownErrorCountAtRequest);

        // Assert
        result.Should().BeFalse();
    }
}

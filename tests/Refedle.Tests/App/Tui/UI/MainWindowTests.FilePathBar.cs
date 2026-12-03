using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using Terminal.Gui.Views;

namespace Refedle.Tests.App.Tui.UI;

public sealed partial class MainWindowTests
{
    [Fact]
    public void Constructor_WithNoFileOpen_ShowsNoMenuBarAndEmptyPathBarOnFirstRow()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using MainWindow mainWindow = new(app, state);
        app.StopAfterFirstIteration = true;

        // Act
        app.Begin(mainWindow);
        app.LayoutAndDraw();

        // Assert
        mainWindow.SubViews.OfType<MenuBar>().Should().BeEmpty();
        FilePathBar pathBar = mainWindow.SubViews.OfType<FilePathBar>().Should().ContainSingle().Which;
        pathBar.Frame.X.Should().Be(0);
        pathBar.Frame.Y.Should().Be(0);
        pathBar.Text.Should().BeEmpty();
    }
}

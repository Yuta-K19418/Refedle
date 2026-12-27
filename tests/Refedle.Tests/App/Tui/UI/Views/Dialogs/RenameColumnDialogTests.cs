using AwesomeAssertions;
using Refedle.App.Tui.UI.Views.Dialogs;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using static Refedle.TestHelpers.App.Tui.UI.ScreenTextReader;

namespace Refedle.Tests.App.Tui.UI.Views.Dialogs;

public sealed class RenameColumnDialogTests
{
    [Fact]
    public void Draw_WithUnderscoreInColumnName_ShowsItUnchanged()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using RenameColumnDialog dialog = new("first_name");

        // Act
        app.Begin(dialog);
        app.LayoutAndDraw();

        // Assert
        ReadScreenText(app).Should().Contain("Current: first_name");
    }
}

using AwesomeAssertions;
using Refedle.App.Tui.UI.Views.Dialogs;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using static Refedle.TestHelpers.App.Tui.UI.ScreenTextReader;

namespace Refedle.Tests.App.Tui.UI.Views.Dialogs;

public sealed class FillColumnDialogTests
{
    [Fact]
    public void Constructor_SetsTitle_ToFillColumn()
    {
        // Arrange
        string columnName = "testColumn";

        // Act
        using FillColumnDialog dialog = new(columnName);

        // Assert
        dialog.Title.Should().Be("Fill Column");
    }

    [Fact]
    public void Value_BeforeInteraction_IsEmptyString()
    {
        // Arrange
        string columnName = "testColumn";

        // Act
        using FillColumnDialog dialog = new(columnName);

        // Assert
        dialog.Value.Should().Be(string.Empty);
    }

    [Fact]
    public void Confirmed_BeforeInteraction_IsFalse()
    {
        // Arrange
        string columnName = "testColumn";

        // Act
        using FillColumnDialog dialog = new(columnName);

        // Assert
        dialog.Confirmed.Should().BeFalse();
    }

    [Fact]
    public void Draw_WithUnderscoreInColumnName_ShowsItUnchanged()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using FillColumnDialog dialog = new("first_name");

        // Act
        app.Begin(dialog);
        app.LayoutAndDraw();

        // Assert
        ReadScreenText(app).Should().Contain("Column: first_name");
    }
}

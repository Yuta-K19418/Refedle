using AwesomeAssertions;
using Refedle.App.Tui.UI.Views.Dialogs;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using static Refedle.TestHelpers.App.Tui.UI.ScreenTextReader;

namespace Refedle.Tests.App.Tui.UI.Views.Dialogs;

public sealed class FormatTimestampDialogTests
{
    [Fact]
    public void Constructor_SetsTitle_ToFormatTimestamp()
    {
        // Arrange
        string columnName = "created_at";

        // Act
        using FormatTimestampDialog dialog = new(columnName);

        // Assert
        dialog.Title.Should().Be("Format Timestamp");
    }

    [Fact]
    public void TargetFormat_BeforeInteraction_IsEmptyString()
    {
        // Arrange
        string columnName = "testColumn";

        // Act
        using FormatTimestampDialog dialog = new(columnName);

        // Assert
        dialog.TargetFormat.Should().Be(string.Empty);
    }

    [Fact]
    public void Confirmed_BeforeInteraction_IsFalse()
    {
        // Arrange
        string columnName = "testColumn";

        // Act
        using FormatTimestampDialog dialog = new(columnName);

        // Assert
        dialog.Confirmed.Should().BeFalse();
    }

    [Fact]
    public void Draw_WithUnderscoreInColumnName_ShowsItUnchanged()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using FormatTimestampDialog dialog = new("first_name");

        // Act
        app.Begin(dialog);
        app.LayoutAndDraw();

        // Assert
        ReadScreenText(app).Should().Contain("Column: first_name");
    }
}

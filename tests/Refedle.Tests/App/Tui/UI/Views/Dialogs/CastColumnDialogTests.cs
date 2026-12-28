using AwesomeAssertions;
using Refedle.App.Tui.UI.Views.Dialogs;
using Refedle.Engine.Types;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using Terminal.Gui.Views;
using static Refedle.TestHelpers.App.Tui.UI.ScreenTextReader;

namespace Refedle.Tests.App.Tui.UI.Views.Dialogs;

public sealed class CastColumnDialogTests
{
    [Fact]
    public void Confirm_FromOkButtonWithNewType_SetsSelectedType()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using CastColumnDialog dialog = new("Score", ColumnType.Text, DataFormat.Csv);
        OptionSelector<ColumnType> selector = dialog.SubViews.OfType<OptionSelector<ColumnType>>().First();
        Button okButton = dialog.Buttons.First(static b => b.Text == "OK");
        selector.Value = ColumnType.WholeNumber;

        // Act
        okButton.InvokeCommand(Command.Accept);

        // Assert
        dialog.Confirmed.Should().BeTrue();
        dialog.SelectedType.Should().Be(ColumnType.WholeNumber);
    }

    [Fact]
    public void Confirm_FromSelectorWithNewType_SetsSelectedType()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using CastColumnDialog dialog = new("Score", ColumnType.Text, DataFormat.Csv);
        OptionSelector<ColumnType> selector = dialog.SubViews.OfType<OptionSelector<ColumnType>>().First();
        selector.Value = ColumnType.WholeNumber;

        // Act
        selector.InvokeCommand(Command.Accept);

        // Assert
        dialog.Confirmed.Should().BeTrue();
        dialog.SelectedType.Should().Be(ColumnType.WholeNumber);
    }

    [Fact]
    public void Draw_WithUnderscoreInColumnName_ShowsItUnchanged()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using CastColumnDialog dialog = new("first_name", ColumnType.Text, DataFormat.Csv);

        // Act
        app.Begin(dialog);
        app.LayoutAndDraw();

        // Assert
        ReadScreenText(app).Should().Contain("Column: first_name");
    }
}

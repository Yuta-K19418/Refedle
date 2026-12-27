using AwesomeAssertions;
using Refedle.App.Tui.UI.Views.Dialogs;
using Refedle.Engine.Models.Actions;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using Terminal.Gui.Views;
using static Refedle.TestHelpers.App.Tui.UI.ScreenTextReader;

namespace Refedle.Tests.App.Tui.UI.Views.Dialogs;

public sealed class FilterColumnDialogTests
{
    private static TextField GetTextField(FilterColumnDialog dialog)
        => dialog.SubViews.OfType<TextField>().First();

    private static OptionSelector<ComparisonType> GetComparisonTypeSelector(FilterColumnDialog dialog)
        => dialog.SubViews.OfType<OptionSelector<ComparisonType>>().First();

    [Fact]
    public void Constructor_SetsTitle_ToFilterColumn()
    {
        // Arrange
        string columnName = "testColumn";

        // Act
        using FilterColumnDialog dialog = new(columnName);

        // Assert
        dialog.Title.Should().Be("Filter Column");
    }

    [Fact]
    public void SelectedOperator_BeforeInteraction_IsNull()
    {
        // Arrange
        string columnName = "testColumn";

        // Act
        using FilterColumnDialog dialog = new(columnName);

        // Assert
        dialog.SelectedOperator.Should().BeNull();
    }

    [Fact]
    public void Value_BeforeInteraction_IsNull()
    {
        // Arrange
        string columnName = "testColumn";

        // Act
        using FilterColumnDialog dialog = new(columnName);

        // Assert
        dialog.Value.Should().BeNull();
    }

    [Fact]
    public void Confirmed_BeforeInteraction_IsFalse()
    {
        // Arrange
        string columnName = "testColumn";

        // Act
        using FilterColumnDialog dialog = new(columnName);

        // Assert
        dialog.Confirmed.Should().BeFalse();
    }

    [Fact]
    public void SelectedComparisonType_BeforeInteraction_IsNull()
    {
        // Arrange
        string columnName = "testColumn";

        // Act
        using FilterColumnDialog dialog = new(columnName);

        // Assert
        dialog.SelectedComparisonType.Should().BeNull();
    }

    [Fact]
    public void Confirm_WithUnparseableNumberValue_KeepsDialogOpenAndShowsError()
    {
        // Arrange — NaN is not a finite number, so Number validation rejects it
        using IApplication app = TestAppFactory.Create();
        using FilterColumnDialog dialog = new("Score");
        TextField textField = GetTextField(dialog);
        OptionSelector<ComparisonType> comparisonTypeSelector = GetComparisonTypeSelector(dialog);
        textField.Text = "NaN";
        comparisonTypeSelector.Value = ComparisonType.Number;

        // Act
        textField.InvokeCommand(Command.Accept);

        // Assert — the dialog stays open (not confirmed) and no selection is recorded
        dialog.Confirmed.Should().BeFalse();
        dialog.SelectedComparisonType.Should().BeNull();
        Label errorLabel = dialog.SubViews.OfType<Label>().Last();
        errorLabel.Text.Should().NotBeEmpty();
    }

    [Fact]
    public void Confirm_WithValidInput_SetsSelectedComparisonType()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using FilterColumnDialog dialog = new("Score");
        TextField textField = GetTextField(dialog);
        OptionSelector<ComparisonType> comparisonTypeSelector = GetComparisonTypeSelector(dialog);
        textField.Text = "100";
        comparisonTypeSelector.Value = ComparisonType.Number;

        // Act
        textField.InvokeCommand(Command.Accept);

        // Assert
        dialog.Confirmed.Should().BeTrue();
        dialog.SelectedComparisonType.Should().Be(ComparisonType.Number);
        dialog.Value.Should().Be("100");
    }

    [Fact]
    public void Draw_WithUnderscoreInColumnName_ShowsItUnchanged()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using FilterColumnDialog dialog = new("first_name");

        // Act
        app.Begin(dialog);
        app.LayoutAndDraw();

        // Assert
        ReadScreenText(app).Should().Contain("Column: first_name");
    }

    [Fact]
    public void Confirm_WithUnderscoresInInvalidValue_DrawsValueUnchangedInError()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        app.Driver?.SetScreenSize(80, 40); // The error row is clipped at the default 25 rows.
        using FilterColumnDialog dialog = new("Score");
        TextField textField = GetTextField(dialog);
        textField.Text = "foo_bar_1";
        GetComparisonTypeSelector(dialog).Value = ComparisonType.Number;
        app.Begin(dialog);

        // Act
        textField.InvokeCommand(Command.Accept);
        app.LayoutAndDraw();

        // Assert
        ReadScreenText(app).Should().Contain("Value 'foo_bar_1' is not parseable");
    }
}

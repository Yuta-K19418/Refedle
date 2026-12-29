using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI.Views;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Views;
using static Refedle.TestHelpers.App.Tui.UI.ScreenTextReader;

namespace Refedle.Tests.App.Tui.UI.Views;

public sealed class PlaceholderViewTests
{
    [Fact]
    public void Draw_WithUnderscoresInFilePath_ShowsPathUnchanged()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        state.StartNewFile("/my_data_dir/sample_file.csv");
        using Window parent = new() { BorderStyle = LineStyle.None };
        using PlaceholderView view = PlaceholderView.Create(state);
        parent.Add(view);

        // Act
        app.Begin(parent);
        app.LayoutAndDraw();

        // Assert
        ReadScreenText(app).Should().Contain("File loaded: /my_data_dir/sample_file.csv");
    }

    [Fact]
    public void Draw_WithUnderscoresInMessageText_ShowsMessageUnchanged()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using AppState state = new();
        using Window parent = new() { BorderStyle = LineStyle.None };
        using PlaceholderView view = PlaceholderView.Create(state);
        view.Text = "Unsupported file format: .my_ext_data";
        parent.Add(view);

        // Act
        app.Begin(parent);
        app.LayoutAndDraw();

        // Assert
        ReadScreenText(app).Should().Contain("Unsupported file format: .my_ext_data");
    }
}

using AwesomeAssertions;
using Refedle.App.Tui.UI.Views;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Views;

namespace Refedle.Tests.App.Tui.UI.Views;

public sealed partial class FilePathBarTests
{
    [Fact]
    public void Draw_WithPath_PaintsWholeRowBlackOnWhite()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using Window parent = new() { Width = ParentWidth, Height = 3, BorderStyle = LineStyle.None };
        using FilePathBar bar = AddBar(parent);
        bar.SetFilePath("/a.csv");

        // Act
        app.Begin(parent);
        app.LayoutAndDraw();

        // Assert
        Cell[,] contents = app.Driver?.Contents ?? throw new InvalidOperationException("the driver captured no screen contents");
        Terminal.Gui.Drawing.Attribute pathCell = contents[0, 0].Attribute ?? throw new InvalidOperationException("no attribute");
        pathCell.Foreground.Argb.Should().Be(new Color(Color.Black).Argb);
        pathCell.Background.Argb.Should().Be(new Color(Color.White).Argb);
        contents[0, 0].Grapheme.Should().Be("/");
        Terminal.Gui.Drawing.Attribute lastCell = contents[0, BarWidth - 1].Attribute ?? throw new InvalidOperationException("no attribute");
        lastCell.Background.Argb.Should().Be(new Color(Color.White).Argb);
        contents[0, BarWidth - 1].Grapheme.Should().Be(" ");
    }
}

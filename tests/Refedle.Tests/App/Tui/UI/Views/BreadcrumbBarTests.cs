using AwesomeAssertions;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine.IO.DrillDown;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Views;
using static Refedle.TestHelpers.App.Tui.UI.ScreenTextReader;

namespace Refedle.Tests.App.Tui.UI.Views;

public sealed class BreadcrumbBarTests
{
    [Fact]
    public void SetPath_WithPath_UpdatesDisplayedText()
    {
        // Arrange
        using BreadcrumbBar bar = new();
        IReadOnlyList<KeyPathSegment> path =
        [
            new KeyPathSegment("data", KeyPathSegmentKind.Key),
            new KeyPathSegment("[0]", KeyPathSegmentKind.Index),
        ];

        // Act
        bar.SetPath(path, collapseIndices: false);

        // Assert
        bar.Text.Should().Be("data[0]");
    }

    [Theory]
    [InlineData("_leading")]
    [InlineData("mid_dle")]
    [InlineData("trailing_")]
    [InlineData("many__underscores")]
    public void SetPath_WithUnderscoresInKey_DrawsThemUnchanged(string key)
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using Window parent = new() { BorderStyle = LineStyle.None };
        using BreadcrumbBar bar = new();
        parent.Add(bar);
        bar.SetPath([new KeyPathSegment(key, KeyPathSegmentKind.Key)], collapseIndices: false);

        // Act
        app.Begin(parent);
        app.LayoutAndDraw();

        // Assert
        ReadScreenText(app).Should().Contain(key);
    }
}

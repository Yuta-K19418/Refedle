using Refedle.App.Tui.UI.Views;
using Terminal.Gui.ViewBase;

namespace Refedle.IntegrationTests.App.Tui.UI;

/// <summary>Reads the text of the placeholder view shown in place of the data view, for assertions.</summary>
internal static class PlaceholderViewText
{
    /// <summary>Gets the text of <paramref name="view"/> when it is a <see cref="PlaceholderView"/>; otherwise <see langword="null"/>.</summary>
    public static string? PlaceholderTextOrNull(View? view) => view is PlaceholderView placeholderView ? placeholderView.Text : null;
}

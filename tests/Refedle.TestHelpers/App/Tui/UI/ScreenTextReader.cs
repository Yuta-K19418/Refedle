using System.Text;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;

namespace Refedle.TestHelpers.App.Tui.UI;

/// <summary>
/// Reads what the headless driver has drawn, row by row.
/// </summary>
internal static class ScreenTextReader
{
    public static string ReadScreenText(IApplication app)
    {
        Cell[,] contents = app.Driver?.Contents ?? throw new InvalidOperationException("the driver captured no screen contents");
        StringBuilder text = new();
        for (int row = 0; row < contents.GetLength(0); row++)
        {
            for (int col = 0; col < contents.GetLength(1); col++)
            {
                text.Append(contents[row, col].Grapheme);
            }

            text.Append('\n');
        }

        return text.ToString();
    }
}

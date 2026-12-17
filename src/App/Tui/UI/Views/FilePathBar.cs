using System.Globalization;
using System.Text;
using Terminal.Gui.Drawing;
using Terminal.Gui.Text;
using Terminal.Gui.ViewBase;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace Refedle.App.Tui.UI.Views;

/// <summary>
/// A single-row bar on the first row (row 0) that shows the path of the currently opened
/// file. When the path does not fit, its leading part is elided so the file name stays
/// visible. Display-only.
/// </summary>
internal sealed class FilePathBar : View
{
    private const string Ellipsis = "…";
    private static readonly Attribute _pathAttribute = new(Color.Black, Color.White);

    private string _path = string.Empty;

    internal FilePathBar()
    {
        X = 0;
        Y = 0;
        Width = Dim.Fill();
        Height = 1;
        HotKeySpecifier = new Rune('\uffff'); // Paths contain '_', which must not act as a hotkey marker.
        ViewportChanged += (_, _) => UpdateText();
    }

    /// <summary>
    /// Shows <paramref name="path"/>.
    /// Pass an empty string to clear the display.
    /// </summary>
    /// <param name="path">The full path of the opened file, or empty when none is open.</param>
    internal void SetFilePath(string path)
    {
        _path = path;
        UpdateText();
    }

    private void UpdateText()
    {
        int width = Viewport.Width;
        if (width <= 0 || _path.GetColumns() <= width)
        {
            Text = _path;
            return;
        }

        Text = width == 1
            ? Ellipsis
            : Ellipsis + TakeTailThatFits(_path, width - Ellipsis.GetColumns());
    }

    // Returning true skips the default Text draw, which would use the view's own colors. Padding
    // with spaces extends the white background to the right edge; an empty path draws nothing.
    protected override bool OnDrawingText(DrawContext? context)
    {
        if (Text.Length == 0)
        {
            return true;
        }

        SetAttribute(_pathAttribute);
        int width = Viewport.Width;
        int col = 0;
        foreach (Rune rune in Text.EnumerateRunes())
        {
            int columns = rune.GetColumns();
            if (col + columns > width)
            {
                break;
            }

            AddRune(col, 0, rune);
            col += columns;
        }

        while (col < width)
        {
            AddRune(col, 0, (Rune)' ');
            col++;
        }

        return true;
    }

    // Takes the longest suffix of text whose display width is at most maxColumns, cutting
    // only on text-element (grapheme) boundaries so surrogate pairs are never split.
    private static string TakeTailThatFits(string text, int maxColumns)
    {
        int[] elementStarts = StringInfo.ParseCombiningCharacters(text);
        int usedColumns = 0;
        int tailStart = text.Length;

        for (int i = elementStarts.Length - 1; i >= 0; i--)
        {
            int elementEnd = i + 1 < elementStarts.Length ? elementStarts[i + 1] : text.Length;
            string element = text[elementStarts[i]..elementEnd];
            usedColumns += element.GetColumns();
            if (usedColumns > maxColumns)
            {
                break;
            }

            tailStart = elementStarts[i];
        }

        return text[tailStart..];
    }
}

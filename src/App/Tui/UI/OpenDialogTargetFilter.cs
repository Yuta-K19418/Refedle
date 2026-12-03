using System.Collections.ObjectModel;
using Terminal.Gui.Views;

namespace Refedle.App.Tui.UI;

/// <summary>
/// Restricts an <see cref="OpenDialog"/> to the file types of an <see cref="OpenTarget"/>.
/// FileDialog filters its file list only when it builds the list for a directory, so after the
/// filter changes, the shown directory is moved to its parent and back to build it again.
/// </summary>
internal sealed class OpenDialogTargetFilter
{
    private readonly OpenTargetAllowedType _allowedType = new();

    /// <summary>Makes <paramref name="dialog"/> filter with this instance; call before it is shown.</summary>
    internal void Attach(OpenDialog dialog) => dialog.AllowedTypes = [_allowedType];

    internal void Apply(OpenDialog dialog, OpenTarget target)
    {
        _allowedType.Select(target);

        DropDownList typeList = dialog.SubViews.OfType<DropDownList>().Single();
        string label = _allowedType.ToString();
        typeList.Source = new ListWrapper<string>(new ObservableCollection<string>([label]));
        typeList.Value = label;

        Rebuild(dialog);
    }

    private static void Rebuild(OpenDialog dialog)
    {
        string path = dialog.Path;
        string directory = Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? string.Empty;
        string? parent = Path.GetDirectoryName(directory.TrimEnd(Path.DirectorySeparatorChar));
        if (parent is null)
        {
            return;
        }

        dialog.Path = parent;
        dialog.Path = path;
    }
}

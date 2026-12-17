using Terminal.Gui.Views;

namespace Refedle.App.Tui.UI;

/// <summary>
/// The single file type filter of the Open dialog, whose accepted extensions follow an
/// <see cref="OpenTarget"/>. FileDialog fixes its current filter to the first allowed type when it
/// is first shown and has no public way to change it, so the filter itself has to change instead.
/// </summary>
internal sealed class OpenTargetAllowedType : IAllowedType
{
    private static readonly AllowedType _dataType = new("Data file", ".csv", ".json", ".jsonl");
    private static readonly AllowedType _recipeType = new("YAML file", ".yaml");

    // Written on the UI thread, read by FileDialog while it lists a directory (a search lists on another thread).
    private volatile AllowedType _current = _dataType;

    internal void Select(OpenTarget target) => _current = target == OpenTarget.Recipe ? _recipeType : _dataType;

    public bool IsAllowed(string path) => _current.IsAllowed(path);

    public override string ToString() => _current.ToString();
}

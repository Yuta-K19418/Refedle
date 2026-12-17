using Refedle.App.Tui.UI.Views;

namespace Refedle.App.Tui.UI;

/// <summary>
/// A constructed table view together with the (possibly transformed) source it displays.
/// </summary>
/// <param name="View">The table view.</param>
/// <param name="Source">The source behind the view, before paging and width stabilizing.</param>
internal readonly record struct TableViewResult(MorphTableView View, IExtendedTableSource Source);

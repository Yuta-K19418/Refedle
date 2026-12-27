using System.Text;
using Terminal.Gui.Views;

namespace Refedle.App.Tui.UI.Views.Dialogs;

/// <summary>
/// Modal dialog for confirming column deletion.
/// </summary>
internal sealed class DeleteColumnDialog : Dialog
{
    /// <summary>
    /// Gets a value indicating whether the user confirmed the deletion.
    /// </summary>
    internal bool Confirmed { get; private set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="DeleteColumnDialog"/> class.
    /// </summary>
    /// <param name="columnName">The name of the column to be deleted, shown in the prompt.</param>
    internal DeleteColumnDialog(string columnName)
    {
        Title = "Delete Column";

        Label label = new()
        {
            Text = $"Delete column '{columnName}'?",
            HotKeySpecifier = new Rune('\uffff'), // Column names contain '_', which must not act as a hotkey marker.
            X = 0,
            Y = 0,
        };
        Add(label);

        Button yesButton = new() { Text = "Yes" };
        Button noButton = new() { Text = "No" };

        yesButton.Accepting += (sender, e) =>
        {
            e.Handled = true;
            Confirmed = true;
            App?.RequestStop();
        };

        AddButton(yesButton);
        AddButton(noButton);
    }
}

using Refedle.App.Tui.UI.Views;
using Refedle.App.Tui.UI.Views.Dialogs;
using Refedle.App.Tui.UI.Views.JsonRangeTreeNodes;
using Refedle.App.Tui.UI.Views.JsonTreeNodes;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Types;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Refedle.App.Tui.UI;

/// <summary>
/// Handles global keyboard shortcuts for Refedle application.
/// </summary>
internal sealed class AppKeyHandler(
    IApplication app,
    AppState state,
    ViewManager viewManager,
    FileDialogHandler fileDialogHandler,
    RecipeCommandHandler recipeCommandHandler) : IDisposable
{
    private readonly IApplication _app = app;
    private readonly AppState _state = state;
    private readonly ViewManager _viewManager = viewManager;
    private readonly FileDialogHandler _fileDialogHandler = fileDialogHandler;
    private readonly RecipeCommandHandler _recipeCommandHandler = recipeCommandHandler;

    private bool _disposed;

    /// <summary>
    /// Determines whether the specified key code corresponds to a global application shortcut.
    /// </summary>
    /// <param name="keyCode">The key code to check.</param>
    /// <returns><c>true</c> if the key is a global shortcut; <c>false</c> otherwise.</returns>
    internal static bool IsGlobalShortcut(KeyCode keyCode)
    {
        KeyCode baseKey = keyCode & ~(KeyCode.ShiftMask | KeyCode.CtrlMask | KeyCode.AltMask);
        return baseKey is KeyCode.O or KeyCode.S or KeyCode.Q or KeyCode.T or KeyCode.X or KeyCode.C or KeyCode.Backspace or (KeyCode)'?';
    }

    internal void Subscribe()
    {
        _app.Keyboard.KeyDown -= OnGlobalKeyDown;
        _app.Keyboard.KeyDown += OnGlobalKeyDown;
    }

    /// <summary>
    /// Handles quit shortcut (q).
    /// Confirms with user if there are unsaved changes.
    /// </summary>
    /// <returns><c>true</c> if the key was handled; <c>false</c> otherwise.</returns>
    private bool HandleQuit()
    {
        bool hasUnsavedChanges = _state.TryGetDrillDown(out DrillDownState? drillDown)
            ? drillDown.HasUnsavedChanges
            : _state.HasUnsavedChanges;

        if (!hasUnsavedChanges)
        {
            _app.RequestStop();
            return true;
        }

        int? result = MessageBox.Query(
            _app,
            "Quit",
            "You have unsaved changes in your recipe. Quit anyway?",
            "Yes",
            "No"
        );
        if (result == 0)
        {
            _app.RequestStop();
        }

        return true;
    }

    /// <summary>
    /// Handles help overlay shortcut (?).
    /// </summary>
    /// <returns><c>true</c> if the key was handled; <c>false</c> otherwise.</returns>
    private bool HandleHelp()
    {
        HelpDialog dialog = new();
        _app.Run(dialog);
        return true;
    }

    private bool HandleOpen()
    {
        _ = _fileDialogHandler.ShowAsync().ContinueWith(
            t =>
            {
                if (t.IsFaulted && t.Exception is not null)
                {
                    _app.Invoke(() => _viewManager.ShowError(t.Exception.InnerException?.Message ?? t.Exception.Message));
                }
            },
            TaskScheduler.Default
        );
        return true;
    }

    private bool HandleSave()
    {
        _ = _recipeCommandHandler.SaveAsync().ContinueWith(
            t =>
            {
                if (t.IsFaulted && t.Exception is not null)
                {
                    _app.Invoke(() => _viewManager.ShowError(t.Exception.InnerException?.Message ?? t.Exception.Message));
                }
            },
            TaskScheduler.Default
        );
        return true;
    }

    private bool HandleViewToggle()
    {
        if (string.IsNullOrWhiteSpace(_state.CurrentFilePath))
        {
            return false;
        }

        Result<DataFormat> format = FormatDetector.DetectInputFile(_state.CurrentFilePath);
        if (format.IsSuccess && format.Value == DataFormat.JsonLines)
        {
            _ = _viewManager.ToggleJsonLinesModeAsync().ContinueWith(
                t =>
                {
                    if (t.IsFaulted && t.Exception is not null)
                    {
                        _app.Invoke(() => _viewManager.ShowError(t.Exception.InnerException?.Message ?? t.Exception.Message));
                    }
                },
                TaskScheduler.Default
            );
            return true;
        }

        return false;
    }

    internal bool HandleActionMenu()
    {
        View? currentView = _viewManager.GetCurrentView();

        if (currentView is MorphTableView mt)
        {
            return HandleActionMenuForTable(mt);
        }

        if (currentView is MorphTreeView tv)
        {
            return HandleActionMenuForTree(tv);
        }

        return false;
    }

    private bool HandleActionMenuForTable(MorphTableView mt)
    {
        if (mt.Table is not PagedTableSource paged
            || mt.OnMorphAction is null || mt.Value is null)
        {
            return false;
        }

        Result<DataFormat> format = FormatDetector.DetectInputFile(_state.CurrentFilePath);
        if (format.IsFailure)
        {
            _app.Invoke(() => _viewManager.ShowError(format.Error));
            return false;
        }

        ColumnActionHandler handler = new(
            _app, paged.Inner, mt.Value.SelectedCell.X,
            mt.OnMorphAction, format.Value, mt.IsRowIndexComplete);

        string? selectedAction = null;
        ActionMenuDialog dialog = new(ColumnActionHandler.GetAvailableActions(), action => selectedAction = action);
        _app.Run(dialog);

        // Run after the menu is closed so the action's dialogs do not stack on top of it.
        if (selectedAction is not null)
        {
            handler.ExecuteAction(selectedAction);
        }

        return true;
    }

    private bool HandleActionMenuForTree(MorphTreeView tv)
    {
        if (tv.SelectedObject is not ITreeNode selectedNode)
        {
            return false;
        }

        // A range node is a paging container with no JSON identity of its own: the KeyPath
        // for it is always empty, so DrillDown would silently aggregate the entire file.
        if (selectedNode is RangeTreeNodeBase)
        {
            return false;
        }

        Result<DataFormat> treeFormat = FormatDetector.DetectInputFile(_state.CurrentFilePath);
        if (treeFormat.IsFailure)
        {
            _app.Invoke(() => _viewManager.ShowError(treeFormat.Error));
            return false;
        }

        if (treeFormat.Value == DataFormat.JsonObject)
        {
            return HandleSingleDrillDown(selectedNode, treeFormat.Value);
        }

        return HandleFullAggregationDrillDown(selectedNode, treeFormat.Value);
    }

    /// <summary>
    /// Single-node DrillDown: JSON Object format only. Requires the selected node to be a
    /// <see cref="JsonArrayTreeNode"/> whose direct children are all <see cref="JsonObjectTreeNode"/>.
    /// </summary>
    private bool HandleSingleDrillDown(ITreeNode selectedNode, DataFormat format)
    {
        if (selectedNode is not JsonArrayTreeNode arrayNode)
        {
            return false;
        }

        IList<ITreeNode> children = arrayNode.Children;
        if (children.Count == 0)
        {
            return false;
        }

        if (children.Any(static c => c is not JsonObjectTreeNode))
        {
            return false;
        }

        SingleDrillDownRequest request = new(
            Format: format,
            NodeBytes: arrayNode.RawJson,
            KeyPath: KeyPathBuilder.Build(selectedNode),
            InitialActionStack: []);

        void onDrillDownConfirmed(string actionName) => _viewManager.DrillDown(request);

        ActionMenuDialog dialog = new(["DrillDown"], onDrillDownConfirmed);
        _app.Run(dialog);
        return true;
    }

    /// <summary>
    /// Full Aggregation DrillDown: JSON Lines / JSON Array format, any node type, always a full file scan.
    /// </summary>
    private bool HandleFullAggregationDrillDown(ITreeNode selectedNode, DataFormat format)
    {
        IReadOnlyList<KeyPathSegment> keyPath = KeyPathBuilder.Build(selectedNode);
        FullAggregationDrillDownRequest request = new(
            Format: format,
            KeyPath: keyPath,
            InitialActionStack: []);

        void onDrillDownConfirmed(string actionName) =>
            _ = _viewManager.FullAggregationDrillDownAsync(request)
                .AsTask()
                .ContinueWith(HandleTaskError, TaskScheduler.Default);

        ActionMenuDialog dialog = new(["DrillDown"], onDrillDownConfirmed);
        _app.Run(dialog);
        return true;
    }

    /// <summary>
    /// Reports an unhandled exception from a fire-and-forget async operation via the error view.
    /// </summary>
    private void HandleTaskError(Task task)
    {
        if (task.IsFaulted && task.Exception is not null)
        {
            _app.Invoke(() => _viewManager.ShowError(task.Exception.InnerException?.Message ?? task.Exception.Message));
        }
    }

    /// <summary>
    /// Handles the clear action stack shortcut (c).
    /// Shows a confirmation dialog and clears the action stack if confirmed.
    /// Does nothing when the action stack is empty.
    /// </summary>
    /// <returns><c>true</c> if the key was handled; <c>false</c> otherwise.</returns>
    internal bool HandleClearActions()
    {
        int currentActionCount = _state.TryGetDrillDown(out DrillDownState? drillDown)
            ? drillDown.ActionStack.Count
            : _state.ActionStack.Count;

        if (currentActionCount == 0)
        {
            return false;
        }

        int? result = MessageBox.Query(
            _app,
            "Clear Actions",
            "Clear all actions from the stack?",
            "Yes",
            "No"
        );
        if (result != 0)
        {
            return true;
        }

        if (_state.TryGetDrillDown(out _))
        {
            _state.ClearDrillDownActions();
            _viewManager.RefreshCurrentTableView();
            return true;
        }

        _state.ClearMorphActions();
        _viewManager.RefreshCurrentTableView();
        return true;
    }

    private bool HandleBackspace()
    {
        if (!_viewManager.IsDrillDownScanRunning)
        {
            return HandleDrillDownBack();
        }

        // A dialog on top keeps the key, so editing in it never cancels the scan.
        if (IsDialogOnTop())
        {
            return false;
        }

        _viewManager.CancelDrillDownScan();
        return true;
    }

    // File dialogs derive from Dialog<TResult>, not from Dialog.
    private bool IsDialogOnTop() => _app.TopRunnableView is Dialog or FileDialog;

    /// <summary>
    /// Handles back navigation from DrillDown (FocusedTable) via the Backspace key.
    /// </summary>
    /// <returns><c>true</c> if the key was handled; <c>false</c> otherwise.</returns>
    private bool HandleDrillDownBack()
    {
        if (!_state.TryGetDrillDown(out _))
        {
            return false;
        }

        _viewManager.ReturnFromDrillDown();
        return true;
    }

    private void OnGlobalKeyDown(object? sender, Key key)
    {
        if (key.Handled)
        {
            return;
        }

        if (IsBlockedDefaultKey(key.KeyCode))
        {
            key.Handled = true;
            return;
        }

        if (IsTextFieldFocused())
        {
            return;
        }

        // Shortcuts like o, s, q, t, x, Backspace should not have Ctrl or Alt modifiers.
        if ((key.KeyCode & (KeyCode.CtrlMask | KeyCode.AltMask)) != KeyCode.Null)
        {
            return;
        }

        key.Handled = DispatchShortcut(key.KeyCode & ~KeyCode.ShiftMask);
    }

    // Terminal.Gui's own keys that quit the app (Esc) or open the menu bar (F10, Alt+F) during a
    // DrillDown scan. A dialog keeps them: it needs Esc to close.
    private bool IsBlockedDefaultKey(KeyCode keyCode) =>
        (keyCode & ~KeyCode.ShiftMask) is KeyCode.Esc or KeyCode.F10 or (KeyCode.F | KeyCode.AltMask)
        && _viewManager.IsDrillDownScanRunning
        && !IsDialogOnTop();

    // During a DrillDown scan the other shortcuts are skipped but left unhandled, so a dialog
    // that is already open still receives the key.
    private bool DispatchShortcut(KeyCode baseKey) => baseKey switch
    {
        KeyCode.Q => HandleQuit(),
        KeyCode.Backspace => HandleBackspace(),
        _ => !_viewManager.IsDrillDownScanRunning && DispatchIdleShortcut(baseKey),
    };

    private bool DispatchIdleShortcut(KeyCode baseKey) => baseKey switch
    {
        KeyCode.O => HandleOpen(),
        KeyCode.S => HandleSave(),
        KeyCode.T => HandleViewToggle(),
        KeyCode.X => HandleActionMenu(),
        KeyCode.C => HandleClearActions(),
        (KeyCode)'?' => HandleHelp(),
        _ => false,
    };

    // Walks up the SuperView chain since focus may be on a child of the TextField
    // (e.g. its internal cursor/selection handling), not the TextField itself.
    private bool IsTextFieldFocused()
    {
        View? focused = _app.Navigation?.GetFocused() ?? _app.TopRunnableView?.MostFocused;
        View? current = focused;
        while (current is not null)
        {
            Type type = current.GetType();
            if (current is TextField || type.Name == "TextField" || type.FullName == "Terminal.Gui.Views.TextField")
            {
                return true;
            }

            current = current.SuperView;
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _app.Keyboard.KeyDown -= OnGlobalKeyDown;
        _disposed = true;
    }
}

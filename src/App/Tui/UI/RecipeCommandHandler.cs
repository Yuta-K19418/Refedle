using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonObject;
using Refedle.Engine.Models;
using Refedle.Engine.Recipes;
using Refedle.Engine.Types;
using Terminal.Gui.App;
using Terminal.Gui.Views;

namespace Refedle.App.Tui.UI;

/// <summary>
/// Handles recipe save and load operations.
/// </summary>
internal sealed class RecipeCommandHandler
{
    private readonly IApplication _app;
    private readonly AppState _state;
    private readonly ViewManager _viewManager;
    private readonly IRecipeManager _recipeManager;

    internal RecipeCommandHandler(
        IApplication app,
        AppState state,
        ViewManager viewManager,
        IRecipeManager? recipeManager = null)
    {
        _app = app;
        _state = state;
        _viewManager = viewManager;
        _recipeManager = recipeManager ?? new RecipeManager();
    }

    /// <summary>
    /// Saves the current recipe. Threading: all AppState access is UI-thread-only, so the capture of
    /// the DrillDown scope, <see cref="AppState.Revision"/> and recipe (before the write) and the
    /// completion continuation (after it, via <c>IApplication.Invoke</c>) both run on the UI thread;
    /// no lock is needed and none is provided.
    /// </summary>
    internal async Task SaveAsync()
    {
        if (_state.CurrentMode is not (ViewMode.CsvTable or ViewMode.JsonLinesTable or ViewMode.JsonLinesTree or ViewMode.FocusedTable))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_state.CurrentFilePath))
        {
            return;
        }

        OpenDialog dialog = new() { Title = "Save Recipe" };
        dialog.AllowedTypes.Add(new AllowedType("YAML file", ".yaml"));

        // Modal dialog: the continuation reads dialog result and AppState (BuildRecipe) on the UI thread.
        await _app.RunAsync(dialog, _state.Cts.Token, errorHandler: null).ConfigureAwait(true);

        if (dialog.Canceled || string.IsNullOrEmpty(dialog.Path))
        {
            return;
        }

        // Captured with BuildRecipe (all on the UI thread) so the flag cleared on success matches
        // the scope and version that were saved, not whatever is current when the write completes.
        DrillDownState? savedDrillDown = CaptureSavedDrillDownScope();
        long savedRevision = _state.Revision;
        Recipe recipe = BuildRecipe();

        Result result = await _recipeManager.SaveAsync(recipe, dialog.Path, _state.Cts.Token).ConfigureAwait(false);

        _app.Invoke(() =>
        {
            if (result.IsFailure)
            {
                _viewManager.ShowError(result.Error);
                return;
            }

            MarkScopeSaved(savedDrillDown, savedRevision);
            MessageBox.Query(_app, "Save Recipe", "Recipe saved successfully.", "OK");
        });
    }

    /// <summary>
    /// Captures the DrillDown session a save from FocusedTable mode covers, or <c>null</c> when the
    /// root Action Stack is the scope being saved — mirroring the scope rule in
    /// <see cref="BuildRecipe"/> so the two never drift apart.
    /// </summary>
    private DrillDownState? CaptureSavedDrillDownScope() =>
        _state.TryGetDrillDown(out DrillDownState? scope) ? scope : null;

    /// <summary>
    /// Clears the unsaved-changes flag of the scope that was just saved: the DrillDown session when
    /// the recipe captured it, the root Action Stack otherwise. The reference check (DrillDown) and
    /// the revision check (root) keep edits made during the async write from being marked saved;
    /// a session that ended meanwhile (e.g. an error view replaced it) is not marked.
    /// </summary>
    private void MarkScopeSaved(DrillDownState? savedDrillDown, long savedRevision)
    {
        if (savedDrillDown is null)
        {
            _state.MarkRecipeSavedIfUnchanged(savedRevision);
            return;
        }

        if (_state.TryGetDrillDown(out DrillDownState? current) && ReferenceEquals(current, savedDrillDown))
        {
            _state.MarkDrillDownSaved();
        }
    }

    /// <summary>
    /// Builds the Recipe to save under the Save Scope rule: a FocusedTable view with an active
    /// DrillDown captures only that DrillDown's scope (KeyPath + ActionStack), never the base
    /// table's AppState.ActionStack. Any other mode — including the error view that replaced a
    /// FocusedTable — captures the base table's ActionStack, with DrillDownKeyPath left unset.
    /// </summary>
    internal Recipe BuildRecipe() =>
        _state.TryGetDrillDown(out DrillDownState? drillDown)
            ? new Recipe
            {
                Name = System.IO.Path.GetFileNameWithoutExtension(_state.CurrentFilePath),
                Actions = drillDown.ActionStack,
                DrillDownKeyPath = drillDown.KeyPath,
                LastModified = System.DateTimeOffset.UtcNow,
            }
            : new Recipe
            {
                Name = System.IO.Path.GetFileNameWithoutExtension(_state.CurrentFilePath),
                Actions = _state.ActionStack,
                LastModified = System.DateTimeOffset.UtcNow,
            };

    /// <summary>
    /// Loads a recipe and applies it to the file session it was requested for. When another file
    /// has been opened, the recipe and any error from loading it are discarded without notice.
    /// Must be called on the UI thread.
    /// </summary>
    /// <param name="path">The recipe file to load.</param>
    /// <param name="fileSessionToken">The token of the file session the recipe is meant for.</param>
    internal ValueTask LoadFromPathAsync(string path, CancellationToken fileSessionToken) =>
        LoadFromPathAsync(path, _state.ShownErrorCount, fileSessionToken);

    /// <summary>
    /// Same as <see cref="LoadFromPathAsync(string, CancellationToken)"/> for a recipe requested earlier.
    /// Once an error has been shown since the request, neither the recipe's DrillDown nor any error
    /// from loading the recipe replaces it. A recipe without a DrillDown path is still applied.
    /// </summary>
    /// <param name="path">The recipe file to load.</param>
    /// <param name="shownErrorCountAtRequest">
    /// <see cref="AppState.ShownErrorCount"/> read when the recipe was requested.
    /// </param>
    /// <param name="fileSessionToken">The token of the file session the recipe is meant for.</param>
    internal async ValueTask LoadFromPathAsync(
        string path,
        int shownErrorCountAtRequest,
        CancellationToken fileSessionToken)
    {
        if (fileSessionToken.IsCancellationRequested)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_state.CurrentFilePath))
        {
            throw new InvalidOperationException("Cannot load recipe: no input file is currently loaded.");
        }

        // Captured before the await so the DrillDown branch never reads AppState off the UI thread.
        string currentFilePath = _state.CurrentFilePath;
        Result<Recipe> result = await _recipeManager.LoadAsync(path, fileSessionToken).ConfigureAwait(false);

        if (result.IsFailure)
        {
            InvokeUnlessKeepingErrorView(
                () => _viewManager.ShowError(result.Error), shownErrorCountAtRequest, fileSessionToken);
            return;
        }

        Recipe recipe = result.Value;
        if (recipe.DrillDownKeyPath is not { } keyPath)
        {
            InvokeForFileSession(
                () =>
                {
                    _state.SetActionStack(recipe.Actions);
                    // Loading counts as saved: the stack now mirrors the recipe file on disk.
                    _state.MarkRecipeSaved();
                    _viewManager.RefreshCurrentTableView();
                },
                fileSessionToken);
            return;
        }

        await LoadDrillDownRecipeAsync(recipe, keyPath, currentFilePath, shownErrorCountAtRequest, fileSessionToken)
            .ConfigureAwait(false);
    }

    // Checked inside the queued callback: a file can be opened after queuing and before it runs.
    private void InvokeForFileSession(Action apply, CancellationToken fileSessionToken) =>
        _app.Invoke(() =>
        {
            if (fileSessionToken.IsCancellationRequested)
            {
                return;
            }

            apply();
        });

    // Checked inside the queued callback: an error can be shown after queuing and before it runs.
    private void InvokeUnlessKeepingErrorView(
        Action apply,
        int shownErrorCountAtRequest,
        CancellationToken fileSessionToken) =>
        InvokeForFileSession(
            () =>
            {
                if (_state.ShouldKeepErrorView(shownErrorCountAtRequest))
                {
                    return;
                }

                apply();
            },
            fileSessionToken);

    /// <summary>
    /// Replays a recipe's recorded DrillDown location: Full Aggregation DrillDown (JSON Lines/Array)
    /// re-scans the whole file by KeyPath; Single DrillDown (JSON Object) resolves the recorded path
    /// against the cached top-level entries. Both request types carry <c>recipe.Actions</c> as their
    /// <c>InitialActionStack</c>, so the resulting <see cref="DrillDownState"/> — and the
    /// FocusedTableTransformer built from it — reflect the recipe's actions from the very first
    /// render, instead of a separate post-hoc patch that a failed transition could leave inconsistent.
    /// </summary>
    private async ValueTask LoadDrillDownRecipeAsync(
        Recipe recipe,
        IReadOnlyList<KeyPathSegment> keyPath,
        string currentFilePath,
        int shownErrorCountAtRequest,
        CancellationToken fileSessionToken)
    {
        Result<DataFormat> formatResult = FormatDetector.DetectInputFile(currentFilePath);
        if (formatResult.IsFailure)
        {
            InvokeUnlessKeepingErrorView(
                () => _viewManager.ShowError(formatResult.Error), shownErrorCountAtRequest, fileSessionToken);
            return;
        }

        DataFormat format = formatResult.Value;
        if (format == DataFormat.JsonObject)
        {
            InvokeUnlessKeepingErrorView(
                () => LoadSingleDrillDownRecipe(recipe, format, keyPath),
                shownErrorCountAtRequest,
                fileSessionToken);
            return;
        }

        if (format is not (DataFormat.JsonLines or DataFormat.JsonArray))
        {
            InvokeUnlessKeepingErrorView(
                () => _viewManager.ShowError(
                    $"This recipe's DrillDown path cannot be replayed against a {format} file."),
                shownErrorCountAtRequest,
                fileSessionToken);
            return;
        }

        if (fileSessionToken.IsCancellationRequested)
        {
            return;
        }

        FullAggregationDrillDownRequest request = new(format, keyPath, recipe.Actions);
        await _viewManager.FullAggregationDrillDownAsync(request, shownErrorCountAtRequest, fileSessionToken)
            .ConfigureAwait(false);
    }

    private void LoadSingleDrillDownRecipe(Recipe recipe, DataFormat format, IReadOnlyList<KeyPathSegment> keyPath)
    {
        if (keyPath.Count == 0)
        {
            _viewManager.ShowError("This recipe's DrillDown path is empty, which is not valid for a JSON Object file.");
            return;
        }

        Result<JsonObjectEntry> entryResult = FindRootEntry(keyPath[0].Value);
        if (entryResult.IsFailure)
        {
            _viewManager.ShowError(entryResult.Error);
            return;
        }

        IReadOnlyList<KeyPathSegment> remainingKeyPath = [.. keyPath.Skip(1)];
        Result<JsonRawBytes> nodeResult = KeyPathNodeResolver.ResolveSingleNode(entryResult.Value.Value, remainingKeyPath);
        if (nodeResult.IsFailure)
        {
            _viewManager.ShowError(nodeResult.Error);
            return;
        }

        SingleDrillDownRequest request = new(format, nodeResult.Value, keyPath, recipe.Actions);
        _viewManager.DrillDown(request);
    }

    private Result<JsonObjectEntry> FindRootEntry(string key)
    {
        JsonObjectEntry? found = _state.JsonObjectEntries?
            .Where(entry => entry.Key == key)
            .Cast<JsonObjectEntry?>()
            .FirstOrDefault();
        if (found is not { } rootEntry)
        {
            return Results.Failure<JsonObjectEntry>(
                $"DrillDown path key \"{key}\" was not found in this file's top-level entries.");
        }

        return Results.Success(rootEntry);
    }
}

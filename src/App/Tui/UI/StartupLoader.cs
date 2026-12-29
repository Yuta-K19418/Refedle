namespace Refedle.App.Tui.UI;

/// <summary>
/// Runs the startup load: opens the input file, then applies the recipe given for it to the
/// file session opened for that input file.
/// </summary>
internal sealed class StartupLoader(
    AppState state,
    FileDialogHandler fileDialogHandler,
    RecipeCommandHandler recipeCommandHandler)
{
    /// <summary>
    /// Opens <paramref name="inputFile"/> and applies <paramref name="recipeFile"/> to it. The recipe
    /// is discarded when another file is opened meanwhile. Neither its DrillDown nor its own errors
    /// replace an error shown after this call. Must be called on the UI thread.
    /// </summary>
    /// <param name="inputFile">The data file to open.</param>
    /// <param name="recipeFile">The recipe to apply, or <c>null</c> to only open the data file.</param>
    internal async Task LoadAsync(string inputFile, string? recipeFile)
    {
        // Captured before the input load, whose failure can be shown before the recipe load starts.
        int shownErrorCountAtRequest = state.ShownErrorCount;

        // Continuation reads AppState; keep it on the UI thread before delegating to recipe I/O.
        CancellationToken? startedSession =
            await fileDialogHandler.HandleFileSelectedAsync(inputFile).ConfigureAwait(true);

        // The recipe was given for this input file, so it is bound to the session opened for it.
        if (startedSession is { } fileSessionToken && recipeFile is not null)
        {
            await recipeCommandHandler.LoadFromPathAsync(recipeFile, shownErrorCountAtRequest, fileSessionToken)
                .ConfigureAwait(false);
        }
    }
}

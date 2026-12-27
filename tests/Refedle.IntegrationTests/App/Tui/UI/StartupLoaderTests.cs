using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.Workers;
using Refedle.Engine;
using Refedle.Engine.IO.JsonObject;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Recipes;
using Refedle.TestHelpers.App.Tui.UI;
using Refedle.TestHelpers.App.Tui.Workers.Schema;
using Refedle.TestHelpers.IO;
using Terminal.Gui.App;
using Terminal.Gui.ViewBase;
using static Refedle.IntegrationTests.App.Tui.UI.TestSchemas;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed class StartupLoaderTests : IDisposable
{
    private readonly TempFileCollection _tempFiles = new();

    public void Dispose() => _tempFiles.Dispose();

    [Fact]
    public async Task LoadAsync_FileSwitchedDuringInputLoad_DoesNotApplyRecipeToNewFile()
    {
        // Arrange
        string inputFile = _tempFiles.Create(".csv", "col1\ndata1");
        string recipeFile = _tempFiles.ReservePath(".yaml");
        RenameColumnAction recipeAction = new() { OldName = "col1", NewName = "renamed" };
        RenameColumnAction newFileAction = new() { OldName = "id", NewName = "newFileId" };
        Recipe recipe = new() { Name = "test", Actions = [recipeAction] };
        Result saveResult = await new RecipeManager().SaveAsync(recipe, recipeFile);
        saveResult.IsSuccess.Should().BeTrue();
        GatedSchemaScanner scanner = new(CreateCsvTextColumnSchema());
        await using LivePumpTestSession<LiveTestContext<StartupLoader>> session =
            await LivePumpTestSession.StartAsync((app, window) =>
            {
                AppState state = new();
                ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
                ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
                RecipeCommandHandler recipeCommandHandler = new(app, state, viewManager);
                FileDialogHandler fileDialogHandler = new(
                    app, state, viewManager, _ => { }, () => { }, _ => scanner, _ => { }, recipeCommandHandler, JsonObjectScanRunner.RunAsync);
                StartupLoader handler = new(fileDialogHandler, recipeCommandHandler);
                return new LiveTestContext<StartupLoader>(state, viewManager, handler);
            });

        // Act
        Task loadTask = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadAsync(inputFile, recipeFile)));
        View? switchedView = null;
        try
        {
            await scanner.Started.WaitAsync(TimeSpan.FromSeconds(30));
            switchedView = await session.InvokeAsync((_, ctx) =>
            {
                string newFilePath = _tempFiles.ReservePath(".json");
                ctx.State.StartNewFile(newFilePath);
                JsonObjectEntry[] entries = [new("orders", """[{"id":"B1"}]"""u8.ToArray())];
                ctx.State.EnterJsonObjectTree(entries);
                ctx.ViewManager.SwitchToJsonObjectTree(entries);
                ctx.State.AddMorphAction(newFileAction);
                return Task.FromResult(ctx.ViewManager.GetCurrentView());
            });
        }
        finally
        {
            scanner.Release();
        }

        await loadTask.WaitAsync(TimeSpan.FromSeconds(30));
        (ViewMode mode, View? currentView, IMorphAction[] actionStack, bool hasUnsavedChanges) = await session.InvokeAsync(
            (_, ctx) => Task.FromResult((
                ctx.State.CurrentMode,
                ctx.ViewManager.GetCurrentView(),
                ctx.State.ActionStack.ToArray(),
                ctx.State.HasUnsavedChanges)));

        // Assert
        mode.Should().Be(ViewMode.JsonObjectTree);
        currentView.Should().BeSameAs(switchedView);
        actionStack.Should().Equal(newFileAction);
        hasUnsavedChanges.Should().BeTrue();
    }

    [Fact]
    public async Task LoadAsync_NoFileSwitch_AppliesRecipeToInputFile()
    {
        // Arrange
        string inputFile = _tempFiles.Create(".csv", "col1\ndata1");
        string recipeFile = _tempFiles.ReservePath(".yaml");
        RenameColumnAction recipeAction = new() { OldName = "col1", NewName = "renamed" };
        Recipe recipe = new() { Name = "test", Actions = [recipeAction] };
        Result saveResult = await new RecipeManager().SaveAsync(recipe, recipeFile);
        saveResult.IsSuccess.Should().BeTrue();
        GatedSchemaScanner scanner = new(CreateCsvTextColumnSchema());
        await using LivePumpTestSession<LiveTestContext<StartupLoader>> session =
            await LivePumpTestSession.StartAsync((app, window) =>
            {
                AppState state = new();
                ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
                ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
                RecipeCommandHandler recipeCommandHandler = new(app, state, viewManager);
                FileDialogHandler fileDialogHandler = new(
                    app, state, viewManager, _ => { }, () => { }, _ => scanner, _ => { }, recipeCommandHandler, JsonObjectScanRunner.RunAsync);
                StartupLoader handler = new(fileDialogHandler, recipeCommandHandler);
                return new LiveTestContext<StartupLoader>(state, viewManager, handler);
            });

        // Act
        Task loadTask = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadAsync(inputFile, recipeFile)));
        try
        {
            await scanner.Started.WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally
        {
            scanner.Release();
        }

        await loadTask.WaitAsync(TimeSpan.FromSeconds(30));
        (string? currentFilePath, ViewMode mode, IMorphAction[] actionStack, bool hasUnsavedChanges) = await session.InvokeAsync(
            (_, ctx) => Task.FromResult((
                ctx.State.CurrentFilePath,
                ctx.State.CurrentMode,
                ctx.State.ActionStack.ToArray(),
                ctx.State.HasUnsavedChanges)));

        // Assert
        currentFilePath.Should().Be(inputFile);
        mode.Should().Be(ViewMode.CsvTable);
        actionStack.Should().Equal(recipeAction);
        hasUnsavedChanges.Should().BeFalse();
    }
}

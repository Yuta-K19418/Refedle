using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.Workers;
using Refedle.Engine;
using Refedle.Engine.IO;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonObject;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Recipes;
using Refedle.TestHelpers.App.Tui.UI;
using Refedle.TestHelpers.App.Tui.Workers.Schema;
using Refedle.TestHelpers.IO;
using Terminal.Gui.App;
using Terminal.Gui.ViewBase;
using static Refedle.IntegrationTests.App.Tui.UI.PlaceholderViewText;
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
                    app, state, viewManager, _ => { }, () => { }, _ => scanner, _ => { }, recipeCommandHandler, new JsonObjectScanRunner());
                StartupLoader handler = new(state, fileDialogHandler, recipeCommandHandler);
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
                    app, state, viewManager, _ => { }, () => { }, _ => scanner, _ => { }, recipeCommandHandler, new JsonObjectScanRunner());
                StartupLoader handler = new(state, fileDialogHandler, recipeCommandHandler);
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

    [Fact]
    public async Task LoadAsync_IndexingFailsBeforeRecipeLoadStarts_KeepsErrorView()
    {
        // Arrange — the file is missing only while the index is built, so the DrillDown itself would succeed
        string content = "{\"user\":{\"name\":\"Alice\"}}\n";
        string inputFile = _tempFiles.Create(".jsonl", content);
        string recipeFile = await CreateUserDrillDownRecipeAsync();
        await using LivePumpTestSession<LiveTestContext<StartupLoader>> session =
            await StartLoaderSessionAsync((viewManager, indexer) =>
            {
                File.Delete(inputFile);
                _ = Record.Exception(() => indexer.BuildIndex());
                File.WriteAllText(inputFile, content);
                viewManager.ShowError("indexing failed");
            });

        // Act
        Task loadTask = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadAsync(inputFile, recipeFile)));
        await loadTask.WaitAsync(TimeSpan.FromSeconds(30));
        (ViewMode mode, string? text) = await session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, PlaceholderTextOrNull(ctx.ViewManager.GetCurrentView()))));

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        text.Should().Be("indexing failed");
    }

    [Fact]
    public async Task LoadAsync_JsonObjectScanFails_KeepsScanErrorView()
    {
        // Arrange
        string inputFile = _tempFiles.Create(".json", "{\"user\":");
        string recipeFile = await CreateUserDrillDownRecipeAsync();
        await using LivePumpTestSession<LiveTestContext<StartupLoader>> session =
            await StartLoaderSessionAsync((_, _) => { });

        // Act
        Task loadTask = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadAsync(inputFile, recipeFile)));
        await loadTask.WaitAsync(TimeSpan.FromSeconds(30));
        string? text = await session.InvokeAsync((_, ctx) =>
            Task.FromResult(PlaceholderTextOrNull(ctx.ViewManager.GetCurrentView())));

        // Assert
        text.Should().StartWith("Error loading JSON Object:");
    }

    private async Task<string> CreateUserDrillDownRecipeAsync()
    {
        string recipeFile = _tempFiles.ReservePath(".yaml");
        Recipe recipe = new()
        {
            Name = "test",
            Actions = [],
            DrillDownKeyPath = [new KeyPathSegment("user", KeyPathSegmentKind.Key)],
        };
        Result saveResult = await new RecipeManager().SaveAsync(recipe, recipeFile);
        saveResult.IsSuccess.Should().BeTrue();
        return recipeFile;
    }

    private static Task<LivePumpTestSession<LiveTestContext<StartupLoader>>> StartLoaderSessionAsync(
        Action<ViewManager, IRowIndexer> onIndexerStart) =>
        LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler recipeCommandHandler = new(app, state, viewManager);
            FileDialogHandler fileDialogHandler = new(
                app, state, viewManager, indexer => onIndexerStart(viewManager, indexer), () => { },
                TestSchemaScannerFactories.Csv, _ => { }, recipeCommandHandler, new JsonObjectScanRunner());
            StartupLoader handler = new(state, fileDialogHandler, recipeCommandHandler);
            return new LiveTestContext<StartupLoader>(state, viewManager, handler);
        });
}

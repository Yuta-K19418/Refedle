using System.Text;
using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.App.Tui.Workers;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonObject;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Recipes;
using Refedle.Engine.Types;
using Refedle.TestHelpers.App.Tui;
using Refedle.TestHelpers.App.Tui.UI;
using Refedle.TestHelpers.App.Tui.Workers.Schema;
using Terminal.Gui.App;
using Terminal.Gui.ViewBase;
using static Refedle.IntegrationTests.App.Tui.UI.PlaceholderViewText;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed partial class RecipeCommandHandlerTests
{
    [Fact]
    public async Task LoadFromPathAsync_NonDrillDownRecipe_SetsBaseActionStack()
    {
        // Arrange
        RenameColumnAction action = new() { OldName = "old", NewName = "new" };
        await SaveRecipeAsync(new Recipe { Name = "test", Actions = [action] }, _recipeFile);

        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_jsonLinesFile);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler handler = new(app, state, viewManager);
            return new LiveTestContext<RecipeCommandHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask());
        IMorphAction[] actionStack = await session.InvokeAsync((_, ctx) => Task.FromResult(ctx.State.ActionStack.ToArray()));

        // Assert
        actionStack.Should().Equal(action);
    }

    [Fact]
    public async Task LoadFromPathAsync_NonDrillDownRecipe_MarksRootStackSaved()
    {
        // Arrange — the session was dirty before the load; loading mirrors the recipe file, so the
        // loaded stack must not count as unsaved changes
        RenameColumnAction action = new() { OldName = "old", NewName = "new" };
        await SaveRecipeAsync(new Recipe { Name = "test", Actions = [action] }, _recipeFile);

        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_jsonLinesFile);
            state.AddMorphAction(new DeleteColumnAction { ColumnName = "stale" });
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler handler = new(app, state, viewManager);
            return new LiveTestContext<RecipeCommandHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask());
        bool hasUnsavedChanges = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.State.HasUnsavedChanges));

        // Assert
        hasUnsavedChanges.Should().BeFalse();
    }

    [Fact]
    public async Task LoadFromPathAsync_DrillDownRecipe_DrillDownSessionStartsClean()
    {
        // Arrange — a replayed DrillDown recipe re-creates the session from the recipe's actions,
        // so the fresh session must start without unsaved changes
        File.WriteAllText(_jsonLinesFile, "{\"user\":{\"name\":\"Alice\"}}\n{\"user\":{\"name\":\"Bob\"}}");

        IReadOnlyList<KeyPathSegment> keyPath = [new KeyPathSegment("user", KeyPathSegmentKind.Key)];
        RenameColumnAction action = new() { OldName = "name", NewName = "fullName" };
        await SaveRecipeAsync(
            new Recipe { Name = "test", Actions = [action], DrillDownKeyPath = keyPath }, _recipeFile);

        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_jsonLinesFile);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler handler = new(app, state, viewManager);
            return new LiveTestContext<RecipeCommandHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask());
        bool? drillDownFlag = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.State.GetDrillDownOrNull()?.HasUnsavedChanges));

        // Assert
        drillDownFlag.Should().BeFalse();
    }

    [Fact]
    public async Task LoadFromPathAsync_JsonObjectRecipeWithMatchingEntry_RendersFocusedTableWithRecipeActionApplied()
    {
        // Arrange
        File.WriteAllText(_jsonObjectFile, """{"orders":[{"id":"A1"},{"id":"A2"}]}""");

        IReadOnlyList<KeyPathSegment> keyPath = [new KeyPathSegment("orders", KeyPathSegmentKind.Key)];
        RenameColumnAction action = new() { OldName = "id", NewName = "orderId" };
        await SaveRecipeAsync(
            new Recipe { Name = "test", Actions = [action], DrillDownKeyPath = keyPath }, _recipeFile);

        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_jsonObjectFile);
            state.EnterJsonObjectTree([new Refedle.Engine.IO.JsonObject.JsonObjectEntry(
                "orders", """[{"id":"A1"},{"id":"A2"}]"""u8.ToArray())]);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler handler = new(app, state, viewManager);
            return new LiveTestContext<RecipeCommandHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask());
        (ViewMode mode, KeyPathSegment[]? drillDownKeyPath, IMorphAction[]? drillDownActionStack, bool isFocusedTableTransformer, string[]? columnNames) =
            await session.InvokeAsync((_, ctx) =>
            {
                View? view = ctx.ViewManager.GetCurrentView();
                bool isTransformer = view is FocusedTableView
                {
                    Table: PagedTableSource { Inner: ColumnWidthStabilizingTableSource { Inner: FocusedTableTransformer } }
                };
                string[]? columns = FocusedTransformerColumnNamesOrNull(view);
                DrillDownState? drillDown = ctx.State.GetDrillDownOrNull();
                return Task.FromResult((
                    ctx.State.CurrentMode,
                    drillDown?.KeyPath.ToArray(),
                    drillDown?.ActionStack.ToArray(),
                    isTransformer,
                    columns));
            });

        // Assert
        mode.Should().Be(ViewMode.FocusedTable);
        drillDownKeyPath.Should().Equal(keyPath);
        drillDownActionStack.Should().Equal(action);

        isFocusedTableTransformer.Should().BeTrue();
        columnNames.Should().ContainSingle(name => name.StartsWith("orderId", StringComparison.Ordinal));
        columnNames.Should().NotContain(name => name.StartsWith("id ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LoadFromPathAsync_JsonObjectRecipeWithDuplicateRootKeys_UsesFirstEntry()
    {
        // Arrange
        File.WriteAllText(_jsonObjectFile, """{"orders":[{"id":"A1"}]}""");

        IReadOnlyList<KeyPathSegment> keyPath = [new KeyPathSegment("orders", KeyPathSegmentKind.Key)];
        await SaveRecipeAsync(
            new Recipe { Name = "test", Actions = [new RenameColumnAction { OldName = "first", NewName = "renamed" }], DrillDownKeyPath = keyPath }, _recipeFile);

        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_jsonObjectFile);
            state.EnterJsonObjectTree([
                new Refedle.Engine.IO.JsonObject.JsonObjectEntry("orders", """[{"first":1}]"""u8.ToArray()),
                new Refedle.Engine.IO.JsonObject.JsonObjectEntry("orders", """[{"second":2}]"""u8.ToArray())]);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler handler = new(app, state, viewManager);
            return new LiveTestContext<RecipeCommandHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask());
        string[]? columnNames = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(FocusedTransformerColumnNamesOrNull(ctx.ViewManager.GetCurrentView())));

        // Assert
        columnNames.Should().ContainSingle(name => name.StartsWith("renamed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LoadFromPathAsync_JsonLinesRecipe_RendersFocusedTableWithRecipeActionApplied()
    {
        // Arrange
        File.WriteAllText(_jsonLinesFile, "{\"user\":{\"name\":\"Alice\"}}\n{\"user\":{\"name\":\"Bob\"}}");

        IReadOnlyList<KeyPathSegment> keyPath = [new KeyPathSegment("user", KeyPathSegmentKind.Key)];
        RenameColumnAction action = new() { OldName = "name", NewName = "fullName" };
        await SaveRecipeAsync(
            new Recipe { Name = "test", Actions = [action], DrillDownKeyPath = keyPath }, _recipeFile);

        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_jsonLinesFile);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler handler = new(app, state, viewManager);
            return new LiveTestContext<RecipeCommandHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask());
        (ViewMode mode, KeyPathSegment[]? drillDownKeyPath, IMorphAction[]? drillDownActionStack, bool isFocusedTableTransformer, string[]? columnNames) =
            await session.InvokeAsync((_, ctx) =>
            {
                View? view = ctx.ViewManager.GetCurrentView();
                bool isTransformer = view is FocusedTableView
                {
                    Table: PagedTableSource { Inner: ColumnWidthStabilizingTableSource { Inner: FocusedTableTransformer } }
                };
                string[]? columns = FocusedTransformerColumnNamesOrNull(view);
                DrillDownState? drillDown = ctx.State.GetDrillDownOrNull();
                return Task.FromResult((
                    ctx.State.CurrentMode,
                    drillDown?.KeyPath.ToArray(),
                    drillDown?.ActionStack.ToArray(),
                    isTransformer,
                    columns));
            });

        // Assert
        mode.Should().Be(ViewMode.FocusedTable);
        drillDownKeyPath.Should().Equal(keyPath);
        drillDownActionStack.Should().Equal(action);

        isFocusedTableTransformer.Should().BeTrue();
        columnNames.Should().ContainSingle(name => name.StartsWith("fullName", StringComparison.Ordinal));
        columnNames.Should().NotContain(name => name.StartsWith("name ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LoadFromPathAsync_JsonObjectRecipeWithMissingFirstSegment_ShowsErrorInsteadOfLoadingBaseTable()
    {
        // Arrange — the recorded first segment no longer matches this file's top-level entries
        // (e.g. the file changed since the recipe was saved).
        File.WriteAllText(_jsonObjectFile, """{"orders":[{"id":"A1"}]}""");

        IReadOnlyList<KeyPathSegment> keyPath = [new KeyPathSegment("missing", KeyPathSegmentKind.Key)];
        await SaveRecipeAsync(
            new Recipe { Name = "test", Actions = [], DrillDownKeyPath = keyPath }, _recipeFile);

        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_jsonObjectFile);
            state.EnterJsonObjectTree([new Refedle.Engine.IO.JsonObject.JsonObjectEntry(
                "orders", """[{"id":"A1"}]"""u8.ToArray())]);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler handler = new(app, state, viewManager);
            return new LiveTestContext<RecipeCommandHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask());
        (ViewMode mode, bool isPlaceholder, string? placeholderText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((ctx.State.CurrentMode, view is PlaceholderView, text));
        });

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        isPlaceholder.Should().BeTrue();
        placeholderText.Should().Contain("not found");
    }

    [Fact]
    public async Task LoadFromPathAsync_JsonObjectRecipeWithEmptyDrillDownKeyPath_ShowsDistinctError()
    {
        // Arrange — an empty DrillDownKeyPath against a JSON Object file: e.g. hand-edited YAML,
        // or a Full Aggregation DrillDown recipe mistakenly loaded against a JSON Object file.
        File.WriteAllText(_jsonObjectFile, """{"orders":[{"id":"A1"}]}""");

        await SaveRecipeAsync(
            new Recipe { Name = "test", Actions = [], DrillDownKeyPath = [] }, _recipeFile);

        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_jsonObjectFile);
            state.EnterJsonObjectTree([new Refedle.Engine.IO.JsonObject.JsonObjectEntry(
                "orders", """[{"id":"A1"}]"""u8.ToArray())]);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler handler = new(app, state, viewManager);
            return new LiveTestContext<RecipeCommandHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask());
        (ViewMode mode, bool isPlaceholder, string? placeholderText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((ctx.State.CurrentMode, view is PlaceholderView, text));
        });

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        isPlaceholder.Should().BeTrue();
        placeholderText.Should().Contain("empty");
    }

    [Fact]
    public async Task LoadFromPathAsync_DrillDownRecipeAgainstCsvFile_ShowsErrorInsteadOfCrashing()
    {
        // Arrange — CSV is not a Full Aggregation DrillDown format (only JSON Lines/Array are),
        // so this must surface an explicit error rather than reach FullAggregationScanner.Scan,
        // which throws UnreachableException for any other format.
        File.WriteAllText(_csvFile, "id,name\n1,Alice\n");

        IReadOnlyList<KeyPathSegment> keyPath = [new KeyPathSegment("user", KeyPathSegmentKind.Key)];
        await SaveRecipeAsync(
            new Recipe { Name = "test", Actions = [], DrillDownKeyPath = keyPath }, _recipeFile);

        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_csvFile);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler handler = new(app, state, viewManager);
            return new LiveTestContext<RecipeCommandHandler>(state, viewManager, handler);
        });

        // Act
        Func<Task> act = async () =>
            await session.InvokeAsync((_, ctx) => ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask());

        // Assert
        await act.Should().NotThrowAsync();
        (bool isPlaceholder, string? placeholderText) = await session.InvokeAsync((_, ctx) =>
        {
            View? view = ctx.ViewManager.GetCurrentView();
            string? text = PlaceholderTextOrNull(view);
            return Task.FromResult((view is PlaceholderView, text));
        });
        isPlaceholder.Should().BeTrue();
        placeholderText.Should().Contain("Csv");
    }

    [Fact]
    public async Task LoadFromPathAsync_JsonLinesRecipeWithUnmatchedKeyPath_EndsExistingDrillDownSessionOnFailure()
    {
        // Arrange — the scan finds no matching rows, so FullAggregationDrillDownAsync fails and the
        // error view replaces FocusedTable, which ends the pre-existing DrillDown session.
        File.WriteAllText(_jsonLinesFile, "{\"user\":{\"name\":\"Alice\"}}\n{\"user\":{\"name\":\"Bob\"}}");

        TableSchema existingSchema = new() { SourceFormat = DataFormat.JsonLines, Columns = [new ColumnSchema { Name = "col1", Type = ColumnType.Text }] };
        RenameColumnAction existingAction = new() { OldName = "existing", NewName = "renamed_existing" };
        DrillDownState existingDrillDown = new(
            [new FocusedTableRow(JsonRawBytes.Empty, "[0]")],
            existingSchema,
            ViewMode.JsonLinesTree,
            KeyPath: [new KeyPathSegment("previous", KeyPathSegmentKind.Key)],
            ActionStack: [existingAction]);

        IReadOnlyList<KeyPathSegment> keyPath = [new KeyPathSegment("missing", KeyPathSegmentKind.Key)];
        RenameColumnAction recipeAction = new() { OldName = "name", NewName = "fullName" };
        await SaveRecipeAsync(
            new Recipe { Name = "test", Actions = [recipeAction], DrillDownKeyPath = keyPath }, _recipeFile);

        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session = await LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(_jsonLinesFile);
            state.EnterFocusedTable(existingDrillDown);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler handler = new(app, state, viewManager);
            return new LiveTestContext<RecipeCommandHandler>(state, viewManager, handler);
        });

        // Act
        await session.InvokeAsync((_, ctx) => ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask());
        DrillDownState? drillDown = await session.InvokeAsync((_, ctx) => Task.FromResult(ctx.State.GetDrillDownOrNull()));
        ViewMode mode = await session.InvokeAsync((_, ctx) => Task.FromResult(ctx.State.CurrentMode));

        // Assert
        drillDown.Should().BeNull();
        mode.Should().Be(ViewMode.PlaceholderView);
    }

    [Fact]
    public async Task LoadFromPathAsync_FileSwitchedWhileLoadingNonDrillDownRecipe_LeavesNewFileUnchanged()
    {
        // Arrange
        RenameColumnAction recipeAction = new() { OldName = "old", NewName = "new" };
        Recipe recipe = new() { Name = "test", Actions = [recipeAction] };
        RenameColumnAction newFileAction = new() { OldName = "id", NewName = "newFileId" };
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_jsonLinesFile, recipes);

        // Act — the recipe completes after another file was opened, so its session is already canceled
        Task load = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask()));
        View? switchedView = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(SwitchToNewFile(ctx, newFileAction)));
        recipes.CompleteLoad(Results.Success(recipe));
        await load.WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        await AssertNewFileUnchangedAsync(session, switchedView, newFileAction);
    }

    [Fact]
    public async Task LoadFromPathAsync_FileSwitchedBeforeLoadFails_ShowsNoError()
    {
        // Arrange
        RenameColumnAction newFileAction = new() { OldName = "id", NewName = "newFileId" };
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_jsonLinesFile, recipes);

        // Act — the load fails after the switch, so the error of the replaced file session
        // must never reach the new file's screen
        Task load = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask()));
        View? switchedView = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(SwitchToNewFile(ctx, newFileAction)));
        recipes.CompleteLoad(Results.Failure<Recipe>("broken recipe"));
        await load.WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        await AssertNewFileUnchangedAsync(session, switchedView, newFileAction);
    }

    [Theory]
    [InlineData(".csv", "id,name\n1,Alice\n")]
    [InlineData(".jsonl", "")]
    public async Task LoadFromPathAsync_FileSwitchedBeforeDrillDownFormatError_ShowsNoError(
        string extension,
        string content)
    {
        // Arrange — the DrillDown recipe cannot replay against this data file: CSV is not a
        // DrillDown format, and an empty file fails format detection
        string dataFile = _tempFiles.Create(extension, content);
        IReadOnlyList<KeyPathSegment> keyPath = [new KeyPathSegment("orders", KeyPathSegmentKind.Key)];
        Recipe recipe = new() { Name = "test", Actions = [], DrillDownKeyPath = keyPath };
        RenameColumnAction newFileAction = new() { OldName = "id", NewName = "newFileId" };
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(dataFile, recipes);

        // Act — the format error is raised after the switch, so it must not show on the new file
        Task load = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask()));
        View? switchedView = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(SwitchToNewFile(ctx, newFileAction)));
        recipes.CompleteLoad(Results.Success(recipe));
        await load.WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        await AssertNewFileUnchangedAsync(session, switchedView, newFileAction);
    }

    [Fact]
    public async Task LoadFromPathAsync_FileSwitchedWhileLoadingSingleDrillDownRecipe_DoesNotApplyToNewFile()
    {
        // Arrange — the new file also has an "orders" entry, so an unguarded replay would resolve
        // the recipe against the new file's entries and silently replace its view
        File.WriteAllText(_jsonObjectFile, """{"orders":[{"id":"A1"}]}""");
        IReadOnlyList<KeyPathSegment> keyPath = [new KeyPathSegment("orders", KeyPathSegmentKind.Key)];
        RenameColumnAction recipeAction = new() { OldName = "id", NewName = "recipeId" };
        Recipe recipe = new() { Name = "test", Actions = [recipeAction], DrillDownKeyPath = keyPath };
        RenameColumnAction newFileAction = new() { OldName = "id", NewName = "newFileId" };
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_jsonObjectFile, recipes);

        // Act
        Task load = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask()));
        View? switchedView = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(SwitchToNewFile(ctx, newFileAction)));
        recipes.CompleteLoad(Results.Success(recipe));
        await load.WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        await AssertNewFileUnchangedAsync(session, switchedView, newFileAction);
    }

    [Fact]
    public async Task LoadFromPathAsync_FileSwitchedWhileLoadingFullAggregationRecipe_DoesNotStartScan()
    {
        // Arrange
        File.WriteAllText(_jsonLinesFile, "{\"orders\":[{\"id\":\"A1\"}]}");
        IReadOnlyList<KeyPathSegment> keyPath = [new KeyPathSegment("orders", KeyPathSegmentKind.Key)];
        Recipe recipe = new() { Name = "test", Actions = [], DrillDownKeyPath = keyPath };
        RenameColumnAction newFileAction = new() { OldName = "id", NewName = "newFileId" };
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_jsonLinesFile, recipes);

        // Act — the scan must never start: its loading view would replace the new file's view
        Task load = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask()));
        View? switchedView = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(SwitchToNewFile(ctx, newFileAction)));
        recipes.CompleteLoad(Results.Success(recipe));
        await load.WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        await AssertNewFileUnchangedAsync(session, switchedView, newFileAction);
    }

    [Fact]
    public async Task LoadFromPathAsync_FileSwitchedBeforeQueuedApplyRuns_LeavesNewFileUnchanged()
    {
        // Arrange
        RenameColumnAction recipeAction = new() { OldName = "old", NewName = "new" };
        Recipe recipe = new() { Name = "test", Actions = [recipeAction] };
        RenameColumnAction newFileAction = new() { OldName = "id", NewName = "newFileId" };
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_jsonLinesFile, recipes);

        // Act — the load has finished, but its apply callback is still queued when the switch
        // happens: the token recheck inside that callback must discard the recipe
        Task load = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask()));
        View? switchedView = await session.InvokeAsync((_, ctx) =>
        {
            recipes.CompleteLoad(Results.Success(recipe));
            // The UI thread stays blocked for the whole wait, so the recipe's queued apply
            // callback still has not run when the switch to the new file happens.
            WaitForLoadToComplete(load);
            return Task.FromResult(SwitchToNewFile(ctx, newFileAction));
        });

        // Assert
        await AssertNewFileUnchangedAsync(session, switchedView, newFileAction);
    }

    [Fact]
    public async Task LoadFromPathAsync_WithTokenOfReplacedFileSession_DoesNotLoadRecipe()
    {
        // Arrange
        RenameColumnAction recipeAction = new() { OldName = "old", NewName = "new" };
        Recipe recipe = new() { Name = "test", Actions = [recipeAction] };
        RenameColumnAction newFileAction = new() { OldName = "id", NewName = "newFileId" };
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_jsonLinesFile, recipes);
        recipes.CompleteLoad(Results.Success(recipe));
        (CancellationToken fileSessionToken, View? switchedView) = await session.InvokeAsync((_, ctx) =>
        {
            CancellationToken token = ctx.State.Cts.Token;
            View? view = SwitchToNewFile(ctx, newFileAction);
            return Task.FromResult((token, view));
        });

        // Act
        await session.InvokeAsync(
            (_, ctx) => ctx.Handler.LoadFromPathAsync(_recipeFile, fileSessionToken).AsTask());

        // Assert
        recipes.LoadCallCount.Should().Be(0);
        await AssertNewFileUnchangedAsync(session, switchedView, newFileAction);
    }

    // Mirrors the setup of the other recipe-load tests, wiring the handler to the given manager.
    private static Task<LivePumpTestSession<LiveTestContext<RecipeCommandHandler>>> StartRecipeLoadSessionAsync(
        string dataFile,
        IRecipeManager recipes) =>
        LivePumpTestSession.StartAsync((app, window) =>
        {
            AppState state = new();
            state.StartNewFile(dataFile);
            ModeController modeController = new(state, action => action(), TestUiDispatch.Inline, TestSchemaScannerFactories.JsonLines);
            ViewManager viewManager = new(window, state, modeController, new FilterIndexingRunner(), app.Invoke, action => app.InvokeAsync(action, CancellationToken.None));
            RecipeCommandHandler handler = new(app, state, viewManager, recipes);
            return new LiveTestContext<RecipeCommandHandler>(state, viewManager, handler);
        });

    /// <summary>
    /// Opens a fresh JSON Object file and enters its tree, standing in for the user picking
    /// another file while a recipe load is in flight. The unsaved action proves the new session
    /// has its own state, so the completed recipe overwriting any part of it is detectable.
    /// </summary>
    private View? SwitchToNewFile(LiveTestContext<RecipeCommandHandler> ctx, RenameColumnAction newFileAction)
    {
        string newFilePath = _tempFiles.ReservePath(".json");
        ctx.State.StartNewFile(newFilePath);
        Refedle.Engine.IO.JsonObject.JsonObjectEntry[] entries =
        [
            new("orders", """[{"id":"B1"}]"""u8.ToArray()),
        ];
        ctx.State.EnterJsonObjectTree(entries);
        ctx.ViewManager.SwitchToJsonObjectTree(entries);
        ctx.State.AddMorphAction(newFileAction);
        return ctx.ViewManager.GetCurrentView();
    }

    // Blocks the UI thread until the load Task completes, so the callback the load queued cannot
    // run until the caller has made its change (a file switch or an error). The blocking wait
    // lives here because xUnit forbids it inside a test method (xUnit1031).
    private static void WaitForLoadToComplete(Task load)
    {
        if (!load.Wait(TimeSpan.FromSeconds(30)))
        {
            throw new TimeoutException("The recipe load did not complete within 30 seconds.");
        }
    }

    // The new file's view and state must be exactly what the switch left behind: a recipe that
    // completed against the replaced file session changed nothing.
    private static async Task AssertNewFileUnchangedAsync(
        LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session,
        View? switchedView,
        RenameColumnAction newFileAction)
    {
        (ViewMode mode, View? currentView, IMorphAction[] actionStack, bool hasUnsavedChanges, DrillDownState? drillDown) =
            await session.InvokeAsync((_, ctx) => Task.FromResult((
                ctx.State.CurrentMode,
                ctx.ViewManager.GetCurrentView(),
                ctx.State.ActionStack.ToArray(),
                ctx.State.HasUnsavedChanges,
                ctx.State.GetDrillDownOrNull())));

        mode.Should().Be(ViewMode.JsonObjectTree);
        currentView.Should().BeSameAs(switchedView);
        actionStack.Should().Equal(newFileAction);
        hasUnsavedChanges.Should().BeTrue();
        drillDown.Should().BeNull();
    }

    /// <summary>
    /// A recipe manager whose load blocks until the test completes it with a chosen result,
    /// letting a test switch files while the load is in flight.
    /// </summary>
    private sealed class LoadGatedRecipeManager : IRecipeManager
    {
        private readonly TaskCompletionSource<Result<Recipe>> _load = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int LoadCallCount { get; private set; }

        public void CompleteLoad(Result<Recipe> result) => _load.SetResult(result);

        // The token is ignored on purpose: the load must not react to the file switch the test performs.
        public ValueTask<Result<Recipe>> LoadAsync(string filePath, CancellationToken ct = default)
        {
            LoadCallCount++;
            return new(_load.Task);
        }

        public ValueTask<Result> SaveAsync(Recipe recipe, string filePath, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    [Theory]
    [InlineData(".jsonl", "{\"user\":{\"name\":\"Alice\"}}\n")]
    [InlineData(".json", "[{\"user\":{\"name\":\"Alice\"}}]")]
    public async Task LoadFromPathAsync_ErrorShownWhileFullAggregationRecipeLoads_KeepsErrorView(string extension, string content)
    {
        // Arrange
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_tempFiles.Create(extension, content), recipes);

        // Act
        await ShowErrorWhileRecipeLoadsAsync(session, recipes, Results.Success(UserDrillDownRecipe()));
        (ViewMode mode, string? text) = await ReadPlaceholderAsync(session);

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        text.Should().Be("indexing failed");
    }

    [Theory]
    [InlineData("user", """[{"name":"Alice"}]""")]
    [InlineData("user", """{"name":"Alice"}""")]
    [InlineData("other", """[{"name":"Alice"}]""")]
    public async Task LoadFromPathAsync_ErrorShownWhileJsonObjectRecipeLoads_KeepsErrorView(string key, string value)
    {
        // Arrange — the rows cover a DrillDown that succeeds, one that fails, and a missing key
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_tempFiles.Create(".json", "{}"), recipes);
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.State.EnterJsonObjectTree([new JsonObjectEntry(key, Encoding.UTF8.GetBytes(value))]);
            return Task.CompletedTask;
        });

        // Act
        await ShowErrorWhileRecipeLoadsAsync(session, recipes, Results.Success(UserDrillDownRecipe()));
        (ViewMode mode, string? text) = await ReadPlaceholderAsync(session);

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        text.Should().Be("indexing failed");
    }

    [Theory]
    [InlineData(".csv", "col1\ndata1")]
    [InlineData(".txt", "data")]
    public async Task LoadFromPathAsync_ErrorShownWhileRecipeForUnusableFileLoads_KeepsErrorView(string extension, string content)
    {
        // Arrange — the DrillDown cannot be replayed against these files
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_tempFiles.Create(extension, content), recipes);

        // Act
        await ShowErrorWhileRecipeLoadsAsync(session, recipes, Results.Success(UserDrillDownRecipe()));
        (ViewMode mode, string? text) = await ReadPlaceholderAsync(session);

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        text.Should().Be("indexing failed");
    }

    [Fact]
    public async Task LoadFromPathAsync_ErrorShownWhileUnreadableRecipeLoads_KeepsErrorView()
    {
        // Arrange
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_jsonLinesFile, recipes);

        // Act
        await ShowErrorWhileRecipeLoadsAsync(session, recipes, Results.Failure<Recipe>("broken recipe"));
        (ViewMode mode, string? text) = await ReadPlaceholderAsync(session);

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        text.Should().Be("indexing failed");
    }

    [Fact]
    public async Task LoadFromPathAsync_RequestedWhileErrorIsShown_ReplaysDrillDown()
    {
        // Arrange
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session = await StartRecipeLoadSessionAsync(
            _tempFiles.Create(".jsonl", "{\"user\":{\"name\":\"Alice\"}}\n"), recipes);
        recipes.CompleteLoad(Results.Success(UserDrillDownRecipe()));

        // Act
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.ViewManager.ShowError("indexing failed");
            return ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask();
        });
        ViewMode mode = await session.InvokeAsync((_, ctx) => Task.FromResult(ctx.State.CurrentMode));

        // Assert
        mode.Should().Be(ViewMode.FocusedTable);
    }

    [Fact]
    public async Task LoadFromPathAsync_UnreadableRecipeRequestedWhileErrorIsShown_ShowsRecipeError()
    {
        // Arrange
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_jsonLinesFile, recipes);
        recipes.CompleteLoad(Results.Failure<Recipe>("broken recipe"));

        // Act
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.ViewManager.ShowError("indexing failed");
            return ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask();
        });
        (ViewMode mode, string? text) = await ReadPlaceholderAsync(session);

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        text.Should().Be("broken recipe");
    }

    [Fact]
    public async Task LoadFromPathAsync_ErrorShownBeforeQueuedJsonObjectDrillDownRuns_KeepsErrorView()
    {
        // Arrange
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_tempFiles.Create(".json", "{}"), recipes);
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.State.EnterJsonObjectTree([new JsonObjectEntry("user", """[{"name":"Alice"}]"""u8.ToArray())]);
            return Task.CompletedTask;
        });

        // Act
        await ShowErrorBeforeQueuedCallbackRunsAsync(session, recipes, Results.Success(UserDrillDownRecipe()));
        (ViewMode mode, string? text) = await ReadPlaceholderAsync(session);

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        text.Should().Be("indexing failed");
    }

    [Fact]
    public async Task LoadFromPathAsync_ErrorShownBeforeQueuedRecipeErrorRuns_KeepsErrorView()
    {
        // Arrange
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_jsonLinesFile, recipes);

        // Act
        await ShowErrorBeforeQueuedCallbackRunsAsync(session, recipes, Results.Failure<Recipe>("broken recipe"));
        (ViewMode mode, string? text) = await ReadPlaceholderAsync(session);

        // Assert
        mode.Should().Be(ViewMode.PlaceholderView);
        text.Should().Be("indexing failed");
    }

    [Fact]
    public async Task LoadFromPathAsync_ErrorShownWhileNonDrillDownRecipeLoads_AppliesActionsAndKeepsErrorView()
    {
        // Arrange
        RenameColumnAction recipeAction = new() { OldName = "old", NewName = "new" };
        LoadGatedRecipeManager recipes = new();
        await using LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session =
            await StartRecipeLoadSessionAsync(_jsonLinesFile, recipes);
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.State.AddMorphAction(new DeleteColumnAction { ColumnName = "stale" });
            return Task.CompletedTask;
        });

        // Act
        await ShowErrorWhileRecipeLoadsAsync(
            session, recipes, Results.Success(new Recipe { Name = "test", Actions = [recipeAction] }));
        (ViewMode mode, string? text) = await ReadPlaceholderAsync(session);
        (IMorphAction[] actionStack, bool hasUnsavedChanges) = await session.InvokeAsync(
            (_, ctx) => Task.FromResult((ctx.State.ActionStack.ToArray(), ctx.State.HasUnsavedChanges)));

        // Assert
        actionStack.Should().Equal(recipeAction);
        hasUnsavedChanges.Should().BeFalse();
        mode.Should().Be(ViewMode.PlaceholderView);
        text.Should().Be("indexing failed");
    }

    // The UI thread stays blocked until the load has finished, so the callback it queued cannot
    // run before the error is shown.
    private async Task ShowErrorBeforeQueuedCallbackRunsAsync(
        LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session,
        LoadGatedRecipeManager recipes,
        Result<Recipe> result)
    {
        Task load = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask()));
        await session.InvokeAsync((_, ctx) =>
        {
            recipes.CompleteLoad(result);
            WaitForLoadToComplete(load);
            ctx.ViewManager.ShowError("indexing failed");
            return Task.CompletedTask;
        });
    }

    private static Recipe UserDrillDownRecipe() => new()
    {
        Name = "test",
        Actions = [],
        DrillDownKeyPath = [new KeyPathSegment("user", KeyPathSegmentKind.Key)],
    };

    private async Task ShowErrorWhileRecipeLoadsAsync(
        LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session,
        LoadGatedRecipeManager recipes,
        Result<Recipe> result)
    {
        Task load = await session.InvokeAsync(
            (_, ctx) => Task.FromResult(ctx.Handler.LoadFromPathAsync(_recipeFile, ctx.State.Cts.Token).AsTask()));
        await session.InvokeAsync((_, ctx) =>
        {
            ctx.ViewManager.ShowError("indexing failed");
            return Task.CompletedTask;
        });
        recipes.CompleteLoad(result);
        await load.WaitAsync(TimeSpan.FromSeconds(30));
    }

    private static Task<(ViewMode mode, string? text)> ReadPlaceholderAsync(
        LivePumpTestSession<LiveTestContext<RecipeCommandHandler>> session) =>
        session.InvokeAsync((_, ctx) =>
            Task.FromResult((ctx.State.CurrentMode, PlaceholderTextOrNull(ctx.ViewManager.GetCurrentView()))));
}

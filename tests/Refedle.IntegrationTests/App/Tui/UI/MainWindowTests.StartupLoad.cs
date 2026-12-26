using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Models;
using Refedle.Engine.Recipes;
using Refedle.TestHelpers.IO;
using Terminal.Gui.App;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed partial class MainWindowTests
{
    [Fact]
    public async Task ScheduleStartupLoad_WithFullAggregationRecipe_EntersFocusedTable()
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        string inputFile = tempFiles.Create(".jsonl", "{\"orders\":[{\"id\":1}]}\n");
        string recipeFile = tempFiles.ReservePath(".yaml");
        Recipe recipe = new()
        {
            Name = "test",
            Actions = [],
            DrillDownKeyPath = [new KeyPathSegment("orders", KeyPathSegmentKind.Key)],
        };
        Result saveResult = await new RecipeManager().SaveAsync(recipe, recipeFile);
        saveResult.IsSuccess.Should().BeTrue();
        TaskCompletionSource focusedTableEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using LivePumpTestSession<MainWindowContext> session = await LivePumpTestSession.StartAsync(app =>
        {
            AppState state = new();
            MainWindow mainWindow = new(app, state);
            ObserveFocusedTable(app, state, focusedTableEntered);
            mainWindow.ScheduleStartupLoad(new TuiStartupOptions(inputFile, recipeFile));
            return (mainWindow, new MainWindowContext(state, mainWindow));
        });

        // Act
        await focusedTableEntered.Task.WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        int rowCount = await session.InvokeAsync((_, ctx) =>
            Task.FromResult(CountDrillDownRows(ctx.State)));
        rowCount.Should().Be(1);
    }

    private static int CountDrillDownRows(AppState state) =>
        state.TryGetDrillDown(out DrillDownState? drillDown) ? drillDown.Rows.Count : 0;

    private static void ObserveFocusedTable(IApplication app, AppState state, TaskCompletionSource entered)
    {
        void OnIteration(object? sender, EventArgs<IApplication?> args)
        {
            if (state.CurrentMode != ViewMode.FocusedTable)
            {
                return;
            }

            app.Iteration -= OnIteration;
            entered.SetResult();
        }

        app.Iteration += OnIteration;
    }
}

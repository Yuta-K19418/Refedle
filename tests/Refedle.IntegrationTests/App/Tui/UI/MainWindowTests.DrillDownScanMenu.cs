using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine;
using Refedle.Engine.Models;
using Refedle.Engine.Recipes;
using Refedle.TestHelpers.IO;
using Terminal.Gui.App;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed partial class MainWindowTests
{
    /// <summary>Upper bound that turns a lost notification into a failure instead of a hang.</summary>
    private static readonly TimeSpan DrillDownScanHangLimit = TimeSpan.FromSeconds(10);

    private sealed record DrillDownMenuContext(AppState State, MainWindow MainWindow) : IDisposable
    {
        public void Dispose() => State.Dispose();
    }

    private sealed record MenuItemOutcome(int DialogsBegun, bool StopRequested);

    [Theory]
    [InlineData("_Open")]
    [InlineData("_Save Recipe")]
    [InlineData("_Load Recipe")]
    [InlineData("_Exit")]
    public async Task FileMenuItem_DuringDrillDownScan_DoesNothing(string title)
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        string inputPath = tempFiles.Create(".jsonl", "{\"id\":1}\n");
        string recipePath = await CreateRootDrillDownRecipeAsync(tempFiles);

        TaskCompletionSource<MenuItemOutcome> observed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        await using LivePumpTestSession<DrillDownMenuContext> session = await StartRecipeDrillDownAsync(
            inputPath,
            recipePath,
            (app, mainWindow) => InvokeMenuItem(app, mainWindow, title, observed),
            _ => { });
        MenuItemOutcome outcome = await observed.Task.WaitAsync(DrillDownScanHangLimit);

        // Assert
        outcome.Should().Be(new MenuItemOutcome(DialogsBegun: 0, StopRequested: false));
    }

    [Fact]
    public async Task FileMenu_WhenOpenedDuringDrillDownScan_StaysClosed()
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        string inputPath = tempFiles.Create(".jsonl", "{\"id\":1}\n");
        string recipePath = await CreateRootDrillDownRecipeAsync(tempFiles);

        TaskCompletionSource<bool> observed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        await using LivePumpTestSession<DrillDownMenuContext> session = await StartRecipeDrillDownAsync(
            inputPath,
            recipePath,
            (_, mainWindow) => observed.TrySetResult(TryOpenFileMenu(mainWindow)),
            _ => { });
        bool isOpen = await observed.Task.WaitAsync(DrillDownScanHangLimit);

        // Assert
        isOpen.Should().BeFalse();
    }

    [Theory]
    [InlineData("{\"id\":1}\n", typeof(FocusedTableView))]
    [InlineData("{}\n", typeof(PlaceholderView))]
    public async Task FileMenu_WhenOpenedAfterDrillDownScanEnds_Opens(string content, Type expectedViewType)
    {
        // Arrange — an empty object makes the scan fail
        using TempFileCollection tempFiles = new();
        string inputPath = tempFiles.Create(".jsonl", content);
        string recipePath = await CreateRootDrillDownRecipeAsync(tempFiles);
        TaskCompletionSource<Type> resultShown = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using LivePumpTestSession<DrillDownMenuContext> session = await StartRecipeDrillDownAsync(
            inputPath, recipePath, (_, _) => { }, viewType => resultShown.TrySetResult(viewType));
        Type resultViewType = await resultShown.Task.WaitAsync(DrillDownScanHangLimit);

        // Act — queued behind the callback that showed the result, so it runs after the scan ended
        bool isOpen = await session.InvokeAsync((_, ctx) => Task.FromResult(TryOpenFileMenu(ctx.MainWindow)));

        // Assert
        resultViewType.Should().Be(expectedViewType);
        isOpen.Should().BeTrue();
    }

    [Fact]
    public async Task FileMenuItem_ExitWithoutDrillDownScan_RequestsStop()
    {
        // Arrange
        await using LivePumpTestSession<DrillDownMenuContext> session = await LivePumpTestSession.StartAsync(app =>
        {
            AppState state = new();
            MainWindow mainWindow = new(app, state);
            return (mainWindow, new DrillDownMenuContext(state, mainWindow));
        });

        // Act
        bool stopRequested = await session.InvokeAsync((_, ctx) =>
        {
            FindFileMenuItem(ctx.MainWindow, "_Exit").Action?.Invoke();
            return Task.FromResult(ctx.MainWindow.StopRequested);
        });

        // Assert
        stopRequested.Should().BeTrue();
    }

    private static async Task<string> CreateRootDrillDownRecipeAsync(TempFileCollection tempFiles)
    {
        string recipePath = tempFiles.Create(".yaml", string.Empty);
        Recipe recipe = new() { Name = "drill", Actions = [], DrillDownKeyPath = [] };
        Result saveResult = await new RecipeManager().SaveAsync(recipe, recipePath);
        saveResult.IsSuccess.Should().BeTrue();
        return recipePath;
    }

    // Replays a DrillDown recipe at startup, which opens no dialog, so the main window is on top
    // while the scan is pending. Both notifications are subscribed before the load is scheduled.
    // onScanStart runs inside the swap to the loading view, which is part of the scan's start on
    // the UI thread, so the scan's result cannot be applied in between.
    private static Task<LivePumpTestSession<DrillDownMenuContext>> StartRecipeDrillDownAsync(
        string inputPath,
        string recipePath,
        Action<IApplication, MainWindow> onScanStart,
        Action<Type> onResultShown) =>
        LivePumpTestSession.StartAsync(app =>
        {
            AppState state = new();
            MainWindow mainWindow = new(app, state);
            View contentContainer = FindContentContainer(mainWindow);
            contentContainer.SubViewAdded += (_, args) =>
            {
                if (args.SubView is LoadingView)
                {
                    onScanStart(app, mainWindow);
                    return;
                }

                if (args.SubView is FocusedTableView or PlaceholderView)
                {
                    onResultShown(args.SubView.GetType());
                }
            };
            mainWindow.ScheduleStartupLoad(new TuiStartupOptions(inputPath, recipePath));
            return (mainWindow, new DrillDownMenuContext(state, mainWindow));
        });

    private static IEnumerable<View> FindContentContainerViews(MainWindow mainWindow) =>
        mainWindow.SubViews.SelectMany(view => view.SubViews);

    // The window starts on the file selection view, which sits in the content container.
    private static View FindContentContainer(MainWindow mainWindow) =>
        FindContentContainerViews(mainWindow).OfType<FileSelectionView>().Single().SuperView
        ?? throw new InvalidOperationException("The file selection view is not in a container.");

    // The item is used inside the scan's start, so its guard sees a pending scan. The outcome is
    // reported from a UI callback queued behind whatever the item posted, so a dialog it opens later is
    // still counted. The scan's result may be applied before or after: it opens no dialog.
    private static void InvokeMenuItem(
        IApplication app, MainWindow mainWindow, string title, TaskCompletionSource<MenuItemOutcome> observed)
    {
        // A dialog is stopped from inside its own loop, so a missing guard fails instead of hanging.
        app.Iteration += (_, _) =>
        {
            if (app.TopRunnableView is Dialog or FileDialog)
            {
                app.RequestStop();
            }
        };

        // Stays subscribed: the count must include a dialog that begins after the item's action returned.
        int dialogs = 0;
        app.SessionBegun += (_, _) => dialogs++;
        FindFileMenuItem(mainWindow, title).Action?.Invoke();
        bool stopRequested = mainWindow.StopRequested;

        // Invoke would run inline on the UI thread; a zero timeout is queued.
        app.AddTimeout(TimeSpan.Zero, () =>
        {
            observed.TrySetResult(new MenuItemOutcome(dialogs, stopRequested || mainWindow.StopRequested));
            return false;
        });
    }

    private static MenuBarItem FindFileMenu(MainWindow mainWindow) =>
        mainWindow.SubViews.OfType<MenuBar>().Single().SubViews.OfType<MenuBarItem>().Single();

    private static bool TryOpenFileMenu(MainWindow mainWindow)
    {
        MenuBarItem fileMenu = FindFileMenu(mainWindow);
        fileMenu.PopoverMenuOpen = true;
        return fileMenu.PopoverMenuOpen;
    }

    private static MenuItem FindFileMenuItem(MainWindow mainWindow, string title)
    {
        MenuBarItem fileMenu = FindFileMenu(mainWindow);
        View menuRoot = fileMenu.PopoverMenu?.Root
            ?? throw new InvalidOperationException("The File menu has no items.");
        return menuRoot.SubViews.OfType<MenuItem>().Single(item => item.Title == title);
    }
}

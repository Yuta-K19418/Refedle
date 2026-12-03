using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.App.Tui.UI.Views.Dialogs;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Recipes;
using Refedle.TestHelpers.App.Tui.UI;
using Refedle.TestHelpers.App.Tui.Workers.Schema;
using Refedle.TestHelpers.IO;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed partial class AppKeyHandlerTests
{
    [Theory]
    [InlineData(KeyCode.O)]
    [InlineData(KeyCode.T)]
    [InlineData(KeyCode.S)]
    [InlineData(KeyCode.C)]
    [InlineData(KeyCode.X)]
    [InlineData((KeyCode)'?')]
    [InlineData(KeyCode.T | KeyCode.ShiftMask)]
    public async Task KeyDown_WithBlockedShortcutDuringDrillDownScan_DoesNothing(KeyCode keyCode)
    {
        // Arrange — a pending action gives "c" something to clear
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        fixture.State.AddMorphAction(new DeleteColumnAction { ColumnName = "user" });
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        List<View> openedDialogs = CloseDialogsAsTheyOpen(fixture);
        Task scan = fixture.StartScanAsync("user");
        View? loadingView = fixture.ViewManager.GetCurrentView();

        // Act
        bool handled = fixture.App.Keyboard.RaiseKeyDownEvent(new Key(keyCode));

        // Assert
        handled.Should().BeFalse();
        openedDialogs.Should().BeEmpty();
        fixture.ViewManager.GetCurrentView().Should().BeSameAs(loadingView);
        fixture.State.ActionStack.Should().ContainSingle();

        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task KeyDown_WithHelpShortcutBeforeAndAfterDrillDownScan_OpensHelpEachTime()
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        List<View> openedDialogs = CloseDialogsAsTheyOpen(fixture);

        // Act
        fixture.App.Keyboard.RaiseKeyDownEvent(new Key('?'));
        Task scan = fixture.StartScanAsync("missing");
        fixture.ResumeScan();
        await scan;
        fixture.App.Keyboard.RaiseKeyDownEvent(new Key('?'));

        // Assert
        openedDialogs.Should().HaveCount(2).And.AllBeOfType<HelpDialog>();
    }

    [Fact]
    public async Task KeyDown_WithQDuringDrillDownScan_RequestsStop()
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        fixture.App.StopAfterFirstIteration = true;
        SessionToken? session = fixture.App.Begin(fixture.Window);
        Task scan = fixture.StartScanAsync("user");

        // Act
        bool handled = fixture.App.Keyboard.RaiseKeyDownEvent(Key.Q);

        // Assert
        handled.Should().BeTrue();
        fixture.Window.StopRequested.Should().BeTrue();

        // The result is applied from this thread, so the session ends first
        fixture.App.End(session ?? throw new InvalidOperationException("The session did not begin."));
        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task KeyDown_WithQAndUnsavedChangesDuringDrillDownScan_OpensConfirmationDialog()
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        fixture.State.AddMorphAction(new DeleteColumnAction { ColumnName = "user" });
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        List<View> openedDialogs = CloseDialogsAsTheyOpen(fixture);
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.App.Keyboard.RaiseKeyDownEvent(Key.Q);

        // Assert
        openedDialogs.Should().ContainSingle().Which.Title.Should().Be("Quit");

        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task KeyDown_WithBackspaceDuringDrillDownScan_CancelsItWithoutError()
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        Task scan = fixture.StartScanAsync("user");

        // Act
        bool handled = fixture.App.Keyboard.RaiseKeyDownEvent(Key.Backspace);
        fixture.ResumeScan();
        Func<Task> act = () => scan;

        // Assert
        handled.Should().BeTrue();
        await act.Should().NotThrowAsync();
        fixture.ViewManager.IsDrillDownScanRunning.Should().BeFalse();
        fixture.ViewManager.GetCurrentView().Should().BeOfType<JsonLinesTreeView>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task KeyDown_WithBackspaceAndDialogOnTopDuringDrillDownScan_DoesNotCancel(bool useFileDialog)
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        using ActionMenuDialog actionMenu = new(["DrillDown"], _ => { });
        using OpenDialog openDialog = new();
        fixture.App.StopAfterFirstIteration = true;
        SessionToken? session = useFileDialog ? fixture.App.Begin(openDialog) : fixture.App.Begin(actionMenu);
        // Subscribed after the handler, so it sees whether the handler consumed the key
        bool? consumedByHandler = null;
        fixture.App.Keyboard.KeyDown += (_, key) => consumedByHandler = key.Handled;
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.App.Keyboard.RaiseKeyDownEvent(Key.Backspace);

        // Assert
        consumedByHandler.Should().BeFalse();
        fixture.ViewManager.IsDrillDownScanRunning.Should().BeTrue();

        // The result is applied from this thread, so the session ends first
        fixture.App.End(session ?? throw new InvalidOperationException("The session did not begin."));
        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public async Task KeyDown_WithBackspaceWithoutDrillDownScan_ReturnsFromDrillDown()
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        Task scan = fixture.StartScanAsync("user");
        fixture.ResumeScan();
        await scan;

        // Act
        bool handled = fixture.App.Keyboard.RaiseKeyDownEvent(Key.Backspace);

        // Assert
        handled.Should().BeTrue();
        fixture.State.CurrentMode.Should().Be(ViewMode.JsonLinesTree);
    }

    [Fact]
    public async Task LoadFromPathAsync_WhenDrillDownScanIsCanceledWithBackspace_CompletesWithoutError()
    {
        // Arrange — the recipe replay path, which has no handler for a thrown cancellation
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        Recipe recipe = new()
        {
            Name = "drill",
            Actions = [],
            DrillDownKeyPath = [new KeyPathSegment("user", KeyPathSegmentKind.Key)],
        };
        string recipePath = tempFiles.Create(".yaml", string.Empty);
        Result saveResult = await new RecipeManager().SaveAsync(recipe, recipePath);
        saveResult.IsSuccess.Should().BeTrue();
        RecipeCommandHandler recipeCommandHandler = new(fixture.App, fixture.State, fixture.ViewManager);
        Task load = recipeCommandHandler.LoadFromPathAsync(recipePath).AsTask();
        await fixture.WaitForScanStartAsync(load);

        // Act
        fixture.App.Keyboard.RaiseKeyDownEvent(Key.Backspace);
        fixture.ResumeScan();
        Func<Task> act = () => load;

        // Assert
        await act.Should().NotThrowAsync();
        fixture.ViewManager.GetCurrentView().Should().BeOfType<JsonLinesTreeView>();
    }

    [Fact]
    public async Task KeyDown_WithBackspaceDuringDrillDownScanFromFocusedTable_KeepsFocusedTable()
    {
        // Arrange — a finished DrillDown gives Backspace a session to leave
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        Task firstScan = fixture.StartScanAsync("user");
        fixture.ResumeScan(0);
        await firstScan;
        Task secondScan = fixture.StartScanAsync("user");

        // Act
        bool handled = fixture.App.Keyboard.RaiseKeyDownEvent(Key.Backspace);

        // Assert
        handled.Should().BeTrue();
        fixture.ViewManager.GetCurrentView().Should().BeOfType<FocusedTableView>();

        fixture.ResumeScan(1);
        await secondScan;
    }

    [Theory]
    [InlineData(KeyCode.Esc)]
    [InlineData(KeyCode.F10)]
    [InlineData(KeyCode.F | KeyCode.AltMask)]
    [InlineData(KeyCode.F | KeyCode.AltMask | KeyCode.ShiftMask)]
    public async Task KeyDown_WithQuitOrMenuKeyDuringDrillDownScan_DoesNotReachWindow(KeyCode keyCode)
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        fixture.App.StopAfterFirstIteration = true;
        SessionToken? session = fixture.App.Begin(fixture.Window);
        int receivedKeys = 0;
        fixture.Window.KeyDown += (_, _) => receivedKeys++;
        Task scan = fixture.StartScanAsync("user");

        // Act
        bool handled = fixture.App.Keyboard.RaiseKeyDownEvent(new Key(keyCode));

        // Assert
        handled.Should().BeTrue();
        receivedKeys.Should().Be(0);

        // The result is applied from this thread, so the session ends first
        fixture.App.End(session ?? throw new InvalidOperationException("The session did not begin."));
        fixture.ResumeScan();
        await scan;
    }

    [Theory]
    [InlineData(KeyCode.Esc)]
    [InlineData(KeyCode.F10)]
    [InlineData(KeyCode.F | KeyCode.AltMask)]
    public void KeyDown_WithQuitOrMenuKeyWithoutDrillDownScan_ReachesWindow(KeyCode keyCode)
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        fixture.App.StopAfterFirstIteration = true;
        fixture.App.Begin(fixture.Window);
        int receivedKeys = 0;
        fixture.Window.KeyDown += (_, _) => receivedKeys++;

        // Act
        fixture.App.Keyboard.RaiseKeyDownEvent(new Key(keyCode));

        // Assert
        receivedKeys.Should().Be(1);
    }

    [Theory]
    [InlineData(KeyCode.Esc)]
    [InlineData(KeyCode.X)]
    [InlineData(KeyCode.T)]
    public async Task KeyDown_WithDialogOpenDuringDrillDownScan_IsLeftForDialog(KeyCode keyCode)
    {
        // Arrange — a dialog opened before the scan started stays operable
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        using ActionMenuDialog dialog = new(["DrillDown"], _ => { });
        fixture.App.StopAfterFirstIteration = true;
        SessionToken? session = fixture.App.Begin(dialog);
        // Subscribed after the handler, so it sees whether the handler consumed the key
        bool? consumedByHandler = null;
        fixture.App.Keyboard.KeyDown += (_, key) => consumedByHandler = key.Handled;
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.App.Keyboard.RaiseKeyDownEvent(new Key(keyCode));

        // Assert
        consumedByHandler.Should().BeFalse();

        // The result is applied from this thread, so the session ends first
        fixture.App.End(session ?? throw new InvalidOperationException("The session did not begin."));
        fixture.ResumeScan();
        await scan;
    }

    // File dialogs do not derive from the non-generic Dialog, so they are checked separately
    [Fact]
    public async Task KeyDown_WithEscInFileDialogDuringDrillDownScan_IsLeftForDialog()
    {
        // Arrange
        using TempFileCollection tempFiles = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        using OpenDialog dialog = new();
        fixture.App.StopAfterFirstIteration = true;
        SessionToken? session = fixture.App.Begin(dialog);
        // Subscribed after the handler, so it sees whether the handler consumed the key
        bool? consumedByHandler = null;
        fixture.App.Keyboard.KeyDown += (_, key) => consumedByHandler = key.Handled;
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.App.Keyboard.RaiseKeyDownEvent(Key.Esc);

        // Assert
        consumedByHandler.Should().BeFalse();

        // The result is applied from this thread, so the session ends first
        fixture.App.End(session ?? throw new InvalidOperationException("The session did not begin."));
        fixture.ResumeScan();
        await scan;
    }

    [Fact]
    public void KeyDown_WithMenuKeyDuringFilterScan_IsNotBlocked()
    {
        // Arrange — a filtered FocusedTable shows its own loading view while its scan stays pending
        using TempFileCollection tempFiles = new();
        PendingFilterScanRunner filterScanRunner = new();
        using PendingDrillDownScanFixture fixture = new(tempFiles, filterScanRunner);
        using AppKeyHandler handler = CreateSubscribedHandler(fixture);
        fixture.App.StopAfterFirstIteration = true;
        fixture.App.Begin(fixture.Window);
        int receivedKeys = 0;
        fixture.Window.KeyDown += (_, _) => receivedKeys++;
        (DrillDownState drillDown, GatedDrillDownRows rows) = GatedDrillDownData.CreateGatedDrillDown(1, 1, 2);
        using GatedDrillDownRows disposableRows = rows;
        DrillDownState filtered = drillDown with
        {
            ActionStack = [FilterAction.Create("name", FilterOperator.Contains, ComparisonType.Text, "Match").Value],
        };
        fixture.State.EnterFocusedTable(filtered);
        fixture.ViewManager.SwitchToFocusedTable(filtered);

        // Act
        fixture.App.Keyboard.RaiseKeyDownEvent(Key.F10);

        // Assert
        filterScanRunner.Tokens.Should().ContainSingle();
        fixture.ViewManager.GetCurrentView().Should().BeOfType<LoadingView>();
        fixture.ViewManager.IsDrillDownScanRunning.Should().BeFalse();
        receivedKeys.Should().Be(1);
    }

    private static AppKeyHandler CreateSubscribedHandler(PendingDrillDownScanFixture fixture)
    {
        FileDialogHandler fileDialogHandler = new(
            fixture.App, fixture.State, fixture.ViewManager, _ => { }, () => { }, TestSchemaScannerFactories.Csv, _ => { });
        RecipeCommandHandler recipeCommandHandler = new(fixture.App, fixture.State, fixture.ViewManager);
        AppKeyHandler handler = new(
            fixture.App, fixture.State, fixture.ViewManager, fileDialogHandler, recipeCommandHandler);
        handler.Subscribe();
        return handler;
    }

    // Records each dialog and stops it from inside its own loop, so a shortcut that wrongly runs
    // fails the assertion instead of hanging the test. A stop requested before the loop is lost.
    private static List<View> CloseDialogsAsTheyOpen(PendingDrillDownScanFixture fixture)
    {
        List<View> openedDialogs = [];
        fixture.App.Iteration += (_, _) =>
        {
            if (fixture.App.TopRunnableView is View dialog and (Dialog or FileDialog))
            {
                openedDialogs.Add(dialog);
                fixture.App.RequestStop();
            }
        };
        return openedDialogs;
    }
}

using AwesomeAssertions;
using Refedle.App.Tui.UI;
using Terminal.Gui.Drivers;

namespace Refedle.E2ETests.Tui.MainWindow;

public sealed partial class MainWindowTests
{
    [Fact]
    public async Task OpenDialog_WithRecipeSelectedOnCsvTable_AppliesRecipeToTable()
    {
        // Arrange
        string csvContent = """
            name,age
            Alice,30
            Bob,25
            """;
        string recipeYaml = """
            name: Rename age
            actions:
              - type: Rename
                oldName: age
                newName: years
            """;
        string inputFile = _testDirectory.CreateFile("input.csv", csvContent);
        string recipeFile = _testDirectory.CreateFile("recipe.yaml", recipeYaml);
        Harness.MainWindow.ScheduleStartupLoad(new TuiStartupOptions(inputFile));
        await Harness.WaitForContentsAsync("Alice");

        // Act: open the dialog, choose Recipe with the arrow and space keys (the Data / Recipe
        // selector has focus when the dialog opens), then move to the path field and confirm it.
        Harness.SendKey(KeyCode.O);
        await Harness.WaitForContentsAsync("Open File");
        await Harness.WaitForContentsAsync("○ Recipe");
        Harness.SendKey(KeyCode.CursorRight);
        Harness.SendKey(KeyCode.Space);
        await Harness.WaitForContentsAsync("◉ Recipe");
        Harness.SendKey(KeyCode.Tab);
        Harness.SendKey(KeyCode.Tab);
        Harness.SendKey(KeyCode.Tab);
        Harness.SendKey(KeyCode.Tab);
        Harness.SendKey(KeyCode.Tab);
        Harness.SendKey(KeyCode.Home);
        Harness.SendKey(KeyCode.End | KeyCode.ShiftMask);
        Harness.SendKey(KeyCode.Delete);
        Harness.SendPaste(recipeFile);
        await Harness.WaitForContentsAsync("recipe.yaml");
        Harness.SendKey(KeyCode.Enter);

        // Assert: the recipe's rename shows in the table header
        string[] lines = await Harness.WaitForContentsAsync("years (");
        lines.Should().NotContain(line => line.Contains("age (", StringComparison.Ordinal));
    }
}

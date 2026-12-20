using AwesomeAssertions;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine;
using Refedle.Engine.Models;
using Refedle.Engine.Recipes;
using Refedle.TestHelpers.IO;
using Terminal.Gui.ViewBase;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed partial class RecipeCommandHandlerTests : IDisposable
{
    private readonly TempFileCollection _tempFiles = new();

    private readonly string _jsonObjectFile;

    private readonly string _jsonLinesFile;

    private readonly string _csvFile;

    private readonly string _recipeFile;

    public RecipeCommandHandlerTests()
    {
        _jsonObjectFile = _tempFiles.ReservePath(".json");
        _jsonLinesFile = _tempFiles.ReservePath(".jsonl");
        _csvFile = _tempFiles.ReservePath(".csv");
        _recipeFile = _tempFiles.ReservePath(".yaml");
    }

    public void Dispose() => _tempFiles.Dispose();

    private static async Task SaveRecipeAsync(Recipe recipe, string path)
    {
        Result saveResult = await new RecipeManager().SaveAsync(recipe, path);
        saveResult.IsSuccess.Should().BeTrue();
    }

    private static string[]? FocusedTransformerColumnNamesOrNull(View? view) =>
        view is FocusedTableView
        {
            Table: PagedTableSource { Inner: ColumnWidthStabilizingTableSource { Inner: FocusedTableTransformer } decoratedTable }
        }
            ? [.. decoratedTable.ColumnNames]
            : null;
}

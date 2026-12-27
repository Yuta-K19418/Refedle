using AwesomeAssertions;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed partial class ViewManagerTests
{
    [Fact]
    public async Task IndexingProgressVisibility_WhileDrillDownScanIsPendingAndOnItsTable_IsHiddenUntilReturn()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        List<bool> visibilities = [];
        fixture.ViewManager.IndexingProgressVisibilityChanged += visibilities.Add;

        // Act
        Task scan = fixture.StartScanAsync("user");
        fixture.ResumeScan();
        await scan;
        fixture.ViewManager.ReturnFromDrillDown();

        // Assert — loading view, DrillDown table, restored tree
        visibilities.Should().Equal(false, false, true);
    }

    [Fact]
    public async Task IndexingProgressVisibility_WhenDrillDownScanIsCanceled_IsShownAgain()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        List<bool> visibilities = [];
        fixture.ViewManager.IndexingProgressVisibilityChanged += visibilities.Add;
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.ViewManager.CancelDrillDownScan();
        fixture.ResumeScan();
        await scan;

        // Assert — loading view, restored tree
        visibilities.Should().Equal(false, true);
    }

    [Fact]
    public async Task IndexingProgressVisibility_WhenErrorAbandonsPendingScan_IsShownAgain()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        List<bool> visibilities = [];
        fixture.ViewManager.IndexingProgressVisibilityChanged += visibilities.Add;
        Task scan = fixture.StartScanAsync("user");

        // Act
        fixture.ViewManager.ShowError("indexing failed");
        fixture.ResumeScan();
        await scan;

        // Assert — loading view, error screen; the abandoned scan's end adds nothing
        visibilities.Should().Equal(false, true);
    }

    [Fact]
    public async Task IndexingProgressVisibility_WhenNewFileStartsFromDrillDownTable_IsShownForItsFirstScreen()
    {
        // Arrange — CurrentMode still reads FocusedTable until the new file's first mode change
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync("user");
        fixture.ResumeScan();
        await scan;
        List<bool> visibilities = [];
        fixture.ViewManager.IndexingProgressVisibilityChanged += visibilities.Add;
        fixture.State.StartNewFile(fixture.State.CurrentFilePath);

        // Act
        fixture.ViewManager.SwitchToLoading();

        // Assert
        visibilities.Should().Equal(true);
        fixture.GetStatusBarHints().Should().NotContain("bs:Back");
    }

    [Fact]
    public async Task IndexingProgressVisibility_WhenNewFileTreeArrivesBeforeReplacedScanEnds_IsShown()
    {
        // Arrange — the old file's scan stays pending until resumed
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync("user");
        string newFile = _tempFiles.Create(".jsonl", "{\"id\":1}\n");
        Engine.IO.JsonLines.RowIndexer indexer = new(newFile);
        indexer.BuildIndex();
        fixture.State.StartNewFile(newFile);
        fixture.State.BeginIndexedTreeLoad(indexer);
        fixture.State.EnterJsonLinesTree();
        List<bool> visibilities = [];
        fixture.ViewManager.IndexingProgressVisibilityChanged += visibilities.Add;

        // Act
        fixture.ViewManager.SwitchToJsonLinesTree(indexer);
        bool keysStillBlocked = fixture.ViewManager.IsDrillDownScanRunning;
        fixture.ResumeScan();
        Func<Task> act = () => scan.WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        keysStillBlocked.Should().BeTrue();
        visibilities.Should().Equal(true);
    }
}

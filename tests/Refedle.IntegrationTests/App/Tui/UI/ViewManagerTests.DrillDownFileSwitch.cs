using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.Engine.IO.JsonLines;
using Refedle.TestHelpers.App.Tui;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed partial class ViewManagerTests
{
    [Fact]
    public async Task FullAggregationDrillDownAsync_WhenFileSwitchedBeforeScanReadsState_CancelsWithoutScanningNewFile()
    {
        // Arrange
        using PendingDrillDownScanFixture fixture = new(_tempFiles);
        Task scan = fixture.StartScanAsync("user");
        // Malformed on purpose: scanning it would fail instead of canceling.
        string fileB = _tempFiles.Create(".jsonl", "{\"user\":}\n");
        RowIndexer indexer = new(fileB);
        indexer.BuildIndex();
        fixture.State.StartNewFile(fileB);
        fixture.State.BeginIndexedTreeLoad(indexer);
        fixture.State.EnterJsonLinesTree();
        fixture.ViewManager.SwitchToJsonLinesTree(indexer);
        Terminal.Gui.ViewBase.View? viewAfterSwitch = fixture.ViewManager.GetCurrentView();

        // Act
        fixture.ResumeScan();
        Func<Task> act = () => scan.WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        fixture.ViewManager.IsDrillDownScanRunning.Should().BeFalse();
        fixture.ViewManager.GetCurrentView().Should().BeSameAs(viewAfterSwitch);
        fixture.State.CurrentMode.Should().Be(ViewMode.JsonLinesTree);
        fixture.State.CurrentFilePath.Should().Be(fileB);
        fixture.State.GetDrillDownOrNull().Should().BeNull();
        fixture.GetStatusBarHints().Should().Contain(["o:Open", "?:Help"]);
    }
}

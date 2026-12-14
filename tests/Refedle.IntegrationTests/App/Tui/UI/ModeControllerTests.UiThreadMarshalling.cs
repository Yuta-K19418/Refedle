using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.IO.JsonLines;
using Refedle.Engine.Models;
using Refedle.Engine.Types;
using Refedle.TestHelpers.App.Tui;
using Refedle.TestHelpers.App.Tui.UI;
using Refedle.TestHelpers.App.Tui.Workers.Schema;
using Refedle.TestHelpers.IO;
using Terminal.Gui.App;
using Terminal.Gui.Views;
using static Refedle.TestHelpers.IO.RefinementFixtureFile;

namespace Refedle.IntegrationTests.App.Tui.UI;

public sealed class ModeControllerTests : IDisposable
{
    private readonly TempFile _tempFile = TempFile.ReservePath(".jsonl");

    private readonly string _jsonlFilePath;

    public ModeControllerTests()
    {
        _jsonlFilePath = _tempFile.Path;
    }

    public void Dispose() => _tempFile.Dispose();

    [Fact]
    public async Task ToggleJsonLinesModeAsync_BackgroundSchemaCompletes_RaisesSchemaRefinedOnUiThread()
    {
        // Arrange
        await WriteRefinementFixtureAsync(_jsonlFilePath);
        TaskCompletionSource<TableSchema> refined = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        int callbackThreadId = 0;
        int uiThreadId = 0;
        await using LivePumpTestSession<ModeController> session = await LivePumpTestSession.StartAsync((app, _) =>
        {
            RowIndexer indexer = new(_jsonlFilePath);
            indexer.BuildIndex();
            AppState state = new();
            state.StartNewFile(_jsonlFilePath);
            state.BeginIndexedTreeLoad(indexer);
            state.EnterJsonLinesTree();
            state.SetSchemaRefinedCallback(schema =>
            {
                callbackThreadId = Environment.CurrentManagedThreadId;
                refined.TrySetResult(schema);
            });
            return new ModeController(state, app.Invoke, action => app.InvokeAsync(action, CancellationToken.None), TestSchemaScannerFactories.JsonLines);
        });

        // Act
        await session.InvokeAsync((_, controller) =>
        {
            uiThreadId = Environment.CurrentManagedThreadId;
            return controller.ToggleJsonLinesModeAsync().AsTask();
        });
        TableSchema refinedSchema = await refined.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Assert
        callbackThreadId.Should().Be(uiThreadId);
        refinedSchema.Columns.Select(c => c.Name).Should().Contain("age");
    }

    [Fact]
    public async Task FullAggregationDrillDownAsync_WhenSessionEndsWithUiReadPending_CompletesAsCanceled()
    {
        // Arrange
        using IApplication app = TestAppFactory.Create();
        using Window window = new();
        RowIndexer indexer = new(_jsonlFilePath);
        using AppState state = new();
        state.StartNewFile(_jsonlFilePath);
        state.BeginIndexedTreeLoad(indexer);
        state.EnterJsonLinesTree();
#pragma warning disable CA2025 // The queued task is canceled and awaited before its captured resources are disposed.
        ModeController controller = new(
            state,
            app.Invoke,
            action => app.InvokeAsync(action, CancellationToken.None),
            TestSchemaScannerFactories.JsonLines);
#pragma warning restore CA2025
        FullAggregationDrillDownRequest request = new(
            DataFormat.JsonLines,
            [new KeyPathSegment("user", KeyPathSegmentKind.Key)],
            InitialActionStack: []);
        SessionToken? token = app.Begin(window);
        token.Should().NotBeNull();
        Task<Result<DrillDownState>>? pendingDrillDown = null;
#pragma warning disable CA2025 // The queued task is canceled and awaited before its captured resources are disposed.
        Thread worker = new(() => pendingDrillDown = controller.FullAggregationDrillDownAsync(request).AsTask());
        worker.Start();
        worker.Join();
#pragma warning restore CA2025
        pendingDrillDown.Should().NotBeNull();
        Task<Result<DrillDownState>> drillDown = pendingDrillDown
            ?? throw new InvalidOperationException("The worker did not start the DrillDown.");
        drillDown.IsCompleted.Should().BeFalse();

        // Act
        app.End(token);
        Func<Task> act = () => drillDown;

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        drillDown.IsCanceled.Should().BeTrue();
        state.GetDrillDownOrNull().Should().BeNull();
        state.CurrentMode.Should().Be(ViewMode.JsonLinesTree);
    }
}

using System.Collections.Concurrent;
using AwesomeAssertions;
using Refedle.App.Tui;
using Refedle.App.Tui.UI;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine;
using Refedle.Engine.Models;
using Refedle.Engine.Types;
using Refedle.TestHelpers.App.Tui.UI;
using Terminal.Gui.ViewBase;

namespace Refedle.Tests.App.Tui.UI;

public sealed class DrillDownScanManagerTests
{
    [Fact]
    public async Task RunAsync_BeforeScanEnds_ShowsLoadingViewAndTracksScan()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();

        // Act
        Task run = await harness.StartAsync(scan);

        // Assert
        harness.SwappedViews.Should().ContainSingle().Which.Should().BeOfType<LoadingView>();
        harness.Manager.IsScanRunning.Should().BeTrue();

        scan.SetResult(Results.Failure<DrillDownState>("none"));
        await run;
    }

    [Fact]
    public async Task RunAsync_WhenScanReturns_EndsScanAndAppliesResult()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);
        scan.SetResult(Results.Failure<DrillDownState>("none"));
        await run;

        // Act
        harness.RunQueued();

        // Assert
        harness.Manager.IsScanRunning.Should().BeFalse();
        harness.AppliedResults.Should().ContainSingle().Which.Error.Should().Be("none");
    }

    [Fact]
    public async Task RunAsync_WhenScanThrowsAndUiQueueStopsAfterShowing_CompletesWithoutRethrowing()
    {
        // Arrange — the application loop stops after showing the loading view: the end is never handled
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);

        // Act
        scan.SetException(new InvalidOperationException("scan broke"));
        Func<Task> act = () => run;

        // Assert
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task RunAsync_WhenCanceledElsewhereAndUiQueueStopsAfterShowing_CompletesWithCancellation()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);

        // Act
        scan.SetException(new OperationCanceledException());
        Func<Task> act = () => run;

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task RunAsync_WhenUserCanceledAndUiQueueStopsAfterShowing_CompletesWithoutError()
    {
        // Arrange — the loop stops after showing the loading view
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);
        harness.Manager.Cancel();

        // Act
        scan.SetException(new OperationCanceledException(harness.ScanTokens.Single()));
        Func<Task> act = () => run;

        // Assert
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task RunAsync_WhenScanThrows_ShowsErrorOnceAndRefreshesHintsAfterEndingScan()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);
        scan.SetException(new InvalidOperationException("scan broke"));
        await run;

        // Act
        harness.RunQueued();

        // Assert
        harness.Errors.Should().Equal("scan broke");
        harness.RunningAtEachHintRefresh.Should().Equal(true, false);
        harness.AppliedResults.Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_WhenExceptionMessageIsEmpty_ShowsFallbackMessage()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);
        scan.SetException(new InvalidOperationException(string.Empty));
        await run;

        // Act
        harness.RunQueued();

        // Assert
        harness.Errors.Should().Equal("The DrillDown scan failed (InvalidOperationException).");
        harness.Manager.IsScanRunning.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_WhenShowingErrorThrows_HasAlreadyEndedScan()
    {
        // Arrange
        using Harness harness = new() { ShowErrorFailure = new NotSupportedException("cannot show") };
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);
        scan.SetException(new InvalidOperationException("scan broke"));
        await run;

        // Act
        Action act = harness.RunQueued;

        // Assert
        act.Should().Throw<NotSupportedException>();
        harness.Manager.IsScanRunning.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_WhenCanceledElsewhere_RefreshesHintsWithoutErrorAndRethrows()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);
        scan.SetException(new OperationCanceledException());
        Func<Task> act = () => run;
        await act.Should().ThrowAsync<OperationCanceledException>();

        // Act
        harness.RunQueued();

        // Assert
        harness.Errors.Should().BeEmpty();
        harness.RunningAtEachHintRefresh.Should().Equal(true, false);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancel_BeforeQueuedEndOfScanRuns_ShowsAndAppliesNothing(bool scanThrew)
    {
        // Arrange — the scan has ended; only the callback handling it is still queued
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);
        Harness.End(scan, scanThrew);
        await run;
        harness.Manager.Cancel();

        // Act
        harness.RunQueued();

        // Assert
        harness.Errors.Should().BeEmpty();
        harness.AppliedResults.Should().BeEmpty();
        harness.RestoreCount.Should().Be(1);
    }

    [Fact]
    public async Task Cancel_WhenCancellationResumesScanInline_EndsWithoutError()
    {
        // Arrange — the UI dispatcher runs inline on the UI thread, so canceling re-enters the manager
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        harness.RunsInline = true;
        Task run = harness.Manager.RunAsync(
            async token =>
            {
                await using CancellationTokenRegistration registration =
                    token.Register(() => scan.TrySetCanceled(token));
                return await scan.Task;
            },
            harness.AppliedResults.Add,
            () => false,
            CancellationToken.None).AsTask();

        // Act
        harness.Manager.Cancel();
        Func<Task> act = () => run;

        // Assert
        await act.Should().NotThrowAsync();
        harness.Errors.Should().BeEmpty();
        harness.RestoreCount.Should().Be(1);
        harness.Manager.IsScanRunning.Should().BeFalse();
    }

    [Fact]
    public void Cancel_WithoutPendingScan_DoesNotRestoreView()
    {
        // Arrange
        using Harness harness = new();

        // Act
        harness.Manager.Cancel();

        // Assert
        harness.RestoreCount.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_WhenOlderScanEndsWhileNewerIsPending_KeepsTrackingNewer()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> older = new();
        TaskCompletionSource<Result<DrillDownState>> newer = new();
        Task olderRun = await harness.StartAsync(older);
        Task newerRun = await harness.StartAsync(newer);
        older.SetResult(Results.Failure<DrillDownState>("older"));
        await olderRun;

        // Act
        harness.RunQueued();

        // Assert
        harness.Manager.IsScanRunning.Should().BeTrue();

        newer.SetResult(Results.Failure<DrillDownState>("newer"));
        await newerRun;
    }

    [Fact]
    public async Task Dispose_BeforeQueuedEndRuns_ShowsNoError()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);
        scan.SetException(new InvalidOperationException("scan broke"));
        await run;
        harness.Manager.Dispose();

        // Act
        harness.RunQueued();

        // Assert
        harness.SwappedViews.Should().ContainSingle();
        harness.Errors.Should().BeEmpty();
        harness.Manager.IsScanRunning.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Dispose_BeforeQueuedResultRuns_AppliesNothing(bool succeeded)
    {
        // Arrange — the scan has returned a result; only the callback handling it is still queued
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);
        Harness.Return(scan, succeeded);
        await run;
        harness.Manager.Dispose();

        // Act
        harness.RunNext();

        // Assert
        harness.AppliedResults.Should().BeEmpty();
        harness.Errors.Should().BeEmpty();
        harness.RunningAtEachHintRefresh.Should().Equal(true);
        harness.SwappedViews.Should().ContainSingle();
        harness.Manager.IsScanRunning.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_BeforeUiQueueRuns_DoesNotStartScanUntilLoadingViewIsShown()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        (Task run, Task started) = harness.StartQueued(scan);

        // Act
        bool startedBeforeQueueRuns = started.IsCompleted;
        harness.RunQueued();
        await started;

        // Assert
        startedBeforeQueueRuns.Should().BeFalse();
        harness.SwappedViews.Should().ContainSingle().Which.Should().BeOfType<LoadingView>();

        scan.SetResult(Results.Failure<DrillDownState>("none"));
        await run;
    }

    [Fact]
    public async Task RunAsync_WhenScanEndsAtOnce_HandlesEndAfterLoadingViewIsShown()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        scan.SetResult(Results.Failure<DrillDownState>("none"));
        (Task run, _) = harness.StartQueued(scan);
        int queuedBeforeShown = harness.QueuedCount;
        harness.RunNext();
        await run;
        int queuedAfterScan = harness.QueuedCount;

        // Act
        harness.RunNext();

        // Assert
        queuedBeforeShown.Should().Be(1);
        queuedAfterScan.Should().Be(1);
        harness.Events.Should().Equal("shown", "applied");
        harness.Manager.IsScanRunning.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_WhenDisposedBeforeLoadingViewIsShown_CompletesWithoutStartingScan()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        (Task run, _) = harness.StartQueued(scan);
        harness.Manager.Dispose();

        // Act
        harness.RunQueued();
        await run;

        // Assert
        harness.ScanTokens.Should().BeEmpty();
        harness.SwappedViews.Should().BeEmpty();
        harness.Manager.IsScanRunning.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_WhenErrorViewMustBeKeptBeforeLoadingViewIsShown_ChangesNothing()
    {
        // Arrange — the error view is shown while the loading view is still queued
        using Harness harness = new();
        (Task run, _) = harness.StartQueued(new TaskCompletionSource<Result<DrillDownState>>());
        harness.ShouldKeepErrorView = true;

        // Act
        harness.RunNext();
        await run;

        // Assert
        harness.ScanTokens.Should().BeEmpty();
        harness.SwappedViews.Should().BeEmpty();
        harness.RunningAtEachHintRefresh.Should().BeEmpty();
        harness.Manager.IsScanRunning.Should().BeFalse();
        harness.QueuedCount.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_WhenLoadingViewDispatchIsCanceled_CompletesAsCanceledWithoutStartingScan()
    {
        // Arrange — the awaited loading-view dispatch is held, like a UI loop that stops before showing it
        using Harness harness = new() { HoldsAwaitedDispatch = true };
        (Task run, _) = harness.StartQueued(new TaskCompletionSource<Result<DrillDownState>>());
        run.IsCompleted.Should().BeFalse();

        // Act
        harness.CancelAwaitedDispatch();
        Func<Task> act = () => run;

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        run.IsCanceled.Should().BeTrue();
        harness.ScanTokens.Should().BeEmpty();
        harness.SwappedViews.Should().BeEmpty();
        harness.AppliedResults.Should().BeEmpty();
        harness.Errors.Should().BeEmpty();
        harness.RunningAtEachHintRefresh.Should().BeEmpty();
        harness.RestoreCount.Should().Be(0);
        harness.QueuedCount.Should().Be(0);
        harness.Manager.IsScanRunning.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_WhenShowingLoadingViewThrows_FaultsAndLeavesNoPendingScan()
    {
        // Arrange
        InvalidOperationException failure = new("swap broke");
        using Harness harness = new() { SwapViewFailure = failure };
        (Task run, _) = harness.StartQueued(new TaskCompletionSource<Result<DrillDownState>>());

        // Act
        harness.RunNext();
        Func<Task> act = () => run;

        // Assert
        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(failure);
        run.IsFaulted.Should().BeTrue();
        harness.Manager.IsScanRunning.Should().BeFalse();
        harness.SwappedViews.Should().ContainSingle().Which.Should().BeOfType<LoadingView>();
        harness.RunningAtEachHintRefresh.Should().BeEmpty();
        harness.ScanTokens.Should().BeEmpty();
        harness.AppliedResults.Should().BeEmpty();
        harness.Errors.Should().BeEmpty();
        harness.RestoreCount.Should().Be(0);
        harness.QueuedCount.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_WhenRefreshingHintsThrows_FaultsAndLeavesNoPendingScan()
    {
        // Arrange
        InvalidOperationException failure = new("hints broke");
        using Harness harness = new() { RefreshHintsFailure = failure };
        (Task run, _) = harness.StartQueued(new TaskCompletionSource<Result<DrillDownState>>());

        // Act
        harness.RunNext();
        Func<Task> act = () => run;

        // Assert
        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(failure);
        run.IsFaulted.Should().BeTrue();
        harness.Manager.IsScanRunning.Should().BeFalse();
        harness.SwappedViews.Should().ContainSingle().Which.Should().BeOfType<LoadingView>();
        harness.RunningAtEachHintRefresh.Should().Equal(true);
        harness.ScanTokens.Should().BeEmpty();
        harness.AppliedResults.Should().BeEmpty();
        harness.Errors.Should().BeEmpty();
        harness.RestoreCount.Should().Be(0);
        harness.QueuedCount.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_WhenShowingLoadingViewThrowsOperationCanceled_LeavesNoSessionToCancel()
    {
        // Arrange
        OperationCanceledException failure = new("canceled inside Begin");
        using Harness harness = new() { SwapViewFailure = failure };
        (Task run, _) = harness.StartQueued(new TaskCompletionSource<Result<DrillDownState>>());

        // Act
        harness.RunNext();
        Func<Task> act = () => run;

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>()).Which.Should().BeSameAs(failure);
        run.IsCanceled.Should().BeTrue();
        harness.Manager.IsScanRunning.Should().BeFalse();
        harness.ScanTokens.Should().BeEmpty();
        Action cancel = harness.Manager.Cancel;
        cancel.Should().NotThrow();
        harness.RestoreCount.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_WhenFileSessionReplacedAfterScanReturnsResult_DiscardsResultAndEndsScan()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);

        // Act
        scan.SetResult(Results.Success(Harness.CreateEmptyDrillDown()));
        await run;
        harness.ReplaceFileSession();
        harness.RunQueued();

        // Assert
        harness.AppliedResults.Should().BeEmpty();
        harness.Errors.Should().BeEmpty();
        harness.Manager.IsScanRunning.Should().BeFalse();
        harness.RunningAtEachHintRefresh.Should().Equal(true, false);
    }

    [Fact]
    public async Task RunAsync_WhenFileSessionReplacedWhileScanRunsButScanSucceeds_DiscardsResult()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);

        // Act
        harness.ReplaceFileSession();
        scan.SetResult(Results.Success(Harness.CreateEmptyDrillDown()));
        await run;
        harness.RunQueued();

        // Assert
        harness.AppliedResults.Should().BeEmpty();
        harness.Errors.Should().BeEmpty();
        harness.Manager.IsScanRunning.Should().BeFalse();
        harness.RunningAtEachHintRefresh.Should().Equal(true, false);
    }

    [Fact]
    public async Task RunAsync_WhenFileSessionReplacedWhileScanRuns_CancelsScanTokenAndRethrows()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);

        // Act
        harness.ReplaceFileSession();
        CancellationToken scanToken = harness.ScanTokens.Single();
        bool canceledBySwitch = scanToken.IsCancellationRequested;
        scan.SetException(new OperationCanceledException(scanToken));
        Func<Task> act = () => run.WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        canceledBySwitch.Should().BeTrue();
        await act.Should().ThrowAsync<OperationCanceledException>();
        harness.RunQueued();
        harness.Errors.Should().BeEmpty();
        harness.AppliedResults.Should().BeEmpty();
        harness.Manager.IsScanRunning.Should().BeFalse();
        harness.RunningAtEachHintRefresh.Should().Equal(true, false);
    }

    [Fact]
    public async Task RunAsync_WhenFileSessionReplacedAfterScanReturnsFailure_DoesNotApplyFailure()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);

        // Act
        scan.SetResult(Results.Failure<DrillDownState>("none"));
        await run;
        harness.ReplaceFileSession();
        harness.RunQueued();

        // Assert
        harness.AppliedResults.Should().BeEmpty();
        harness.Errors.Should().BeEmpty();
        harness.Manager.IsScanRunning.Should().BeFalse();
        harness.RunningAtEachHintRefresh.Should().Equal(true, false);
    }

    [Fact]
    public async Task RunAsync_WhenFileSessionReplacedAfterScanThrows_ShowsNoErrorAndEndsScan()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);

        // Act
        scan.SetException(new InvalidOperationException("scan broke"));
        await run;
        harness.ReplaceFileSession();
        harness.RunQueued();

        // Assert
        harness.Errors.Should().BeEmpty();
        harness.Manager.IsScanRunning.Should().BeFalse();
        harness.RunningAtEachHintRefresh.Should().Equal(true, false);
    }

    [Fact]
    public async Task RunAsync_WhenFileSessionReplacedWhileBeginIsQueued_DoesNotStartScan()
    {
        // Arrange — the file session token captured at the call site is canceled before Begin runs.
        // The scan is already complete, so a scan that wrongly starts fails an assertion instead of hanging.
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        scan.SetResult(Results.Failure<DrillDownState>("none"));
        (Task run, _) = harness.StartQueued(scan);

        // Act
        harness.ReplaceFileSession();
        harness.RunQueued();
        await run;

        // Assert
        harness.ScanTokens.Should().BeEmpty();
        harness.SwappedViews.Should().BeEmpty();
        harness.RunningAtEachHintRefresh.Should().BeEmpty();
        harness.AppliedResults.Should().BeEmpty();
        harness.Errors.Should().BeEmpty();
        harness.Manager.IsScanRunning.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_WhenDisposedAfterFileSessionReplaced_DiscardsResultWithoutRefreshingHints()
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);

        // Act
        scan.SetResult(Results.Failure<DrillDownState>("none"));
        await run;
        harness.ReplaceFileSession();
        harness.Manager.Dispose();
        harness.RunQueued();

        // Assert
        harness.AppliedResults.Should().BeEmpty();
        harness.RunningAtEachHintRefresh.Should().Equal(true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_WhenUserCanceledAndFileSessionReplaced_DoesNotRefreshHints(bool scanThrew)
    {
        // Arrange
        using Harness harness = new();
        TaskCompletionSource<Result<DrillDownState>> scan = new();
        Task run = await harness.StartAsync(scan);
        Harness.End(scan, scanThrew);
        await run;

        // Act
        harness.Manager.Cancel();
        harness.ReplaceFileSession();
        harness.RunQueued();

        // Assert
        harness.AppliedResults.Should().BeEmpty();
        harness.Errors.Should().BeEmpty();
        harness.RunningAtEachHintRefresh.Should().Equal(true);
        harness.Manager.IsScanRunning.Should().BeFalse();
    }

    // The manager with a UI queue that runs only when the test says so, unless set to run inline.
    private sealed class Harness : IDisposable
    {
        // A scan resumed on a worker thread queues its end while the test thread runs the queue.
        private readonly ConcurrentQueue<Action> _queued = new();
        // The last one is the current file session, whose token each started scan is given.
        private readonly List<CancellationTokenSource> _fileSessions = [new()];
        // Kept so CancelAwaitedDispatch can end a held awaited dispatch, like a UI loop stopping first.
        private TaskCompletionSource? _awaitedDispatch;

        public Harness()
        {
            Manager = new DrillDownScanManager(
                Dispatch,
                DispatchAsync,
                view =>
                {
                    SwappedViews.Add(view);
                    if (SwapViewFailure is not null)
                    {
                        throw SwapViewFailure;
                    }

                    Events.Add("shown");
                },
                () =>
                {
                    RunningAtEachHintRefresh.Add(Manager?.IsScanRunning ?? false);
                    if (RefreshHintsFailure is not null)
                    {
                        throw RefreshHintsFailure;
                    }
                },
                ShowError,
                () => RestoreCount++);
        }

        public DrillDownScanManager Manager { get; }

        public List<View> SwappedViews { get; } = [];

        public List<bool> RunningAtEachHintRefresh { get; } = [];

        public List<string> Errors { get; } = [];

        public List<Result<DrillDownState>> AppliedResults { get; } = [];

        public List<CancellationToken> ScanTokens { get; } = [];

        public List<string> Events { get; } = [];

        public int QueuedCount => _queued.Count;

        public int RestoreCount { get; private set; }

        public bool RunsInline { get; set; }

        public bool ShouldKeepErrorView { get; set; }

        // When true, the awaited dispatch neither runs nor queues; only CancelAwaitedDispatch ends it.
        public bool HoldsAwaitedDispatch { get; init; }

        public Exception? ShowErrorFailure { get; init; }

        public Exception? SwapViewFailure { get; init; }

        public Exception? RefreshHintsFailure { get; init; }

        // Cancels the held awaited dispatch, so RunAsync is canceled without the scan ever starting.
        public void CancelAwaitedDispatch()
        {
            TaskCompletionSource awaited = _awaitedDispatch ?? throw new InvalidOperationException("No awaited dispatch is held.");
            awaited.SetCanceled();
        }

        // Stands for opening another file: cancels the current session and installs a fresh one.
        public void ReplaceFileSession()
        {
            _fileSessions[^1].Cancel();
            _fileSessions.Add(new CancellationTokenSource());
        }

        // Starts the scan and runs the UI queue, so the loading view is shown and the scan has begun.
        public async Task<Task> StartAsync(TaskCompletionSource<Result<DrillDownState>> scan)
        {
            (Task run, Task started) = StartQueued(scan);
            RunNext();
            await started.WaitAsync(TimeSpan.FromSeconds(30));
            return run;
        }

        // Starts the scan without running the UI queue. The second task completes when the scan is called.
        public (Task run, Task started) StartQueued(TaskCompletionSource<Result<DrillDownState>> scan)
        {
            TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task run = Manager.RunAsync(
                token =>
                {
                    ScanTokens.Add(token);
                    started.SetResult();
                    return new ValueTask<Result<DrillDownState>>(scan.Task);
                },
                result =>
                {
                    Events.Add("applied");
                    AppliedResults.Add(result);
                },
                () => ShouldKeepErrorView,
                _fileSessions[^1].Token).AsTask();
            return (run, started.Task);
        }

        public static void End(TaskCompletionSource<Result<DrillDownState>> scan, bool throwing)
        {
            if (throwing)
            {
                scan.SetException(new InvalidOperationException("scan broke"));
                return;
            }

            scan.SetResult(Results.Failure<DrillDownState>("none"));
        }

        // Unlike End, both outcomes end the scan through the result path, not the exception path.
        public static void Return(TaskCompletionSource<Result<DrillDownState>> scan, bool succeeded)
        {
            if (succeeded)
            {
                scan.SetResult(Results.Success(CreateEmptyDrillDown()));
                return;
            }

            scan.SetResult(Results.Failure<DrillDownState>("none"));
        }

        // The smallest state a successful scan can return; the tests using it discard it before it is read.
        public static DrillDownState CreateEmptyDrillDown()
        {
            TableSchema schema = new()
            {
                SourceFormat = DataFormat.JsonArray,
                Columns = [new ColumnSchema { Name = "name", Type = ColumnType.Text }],
            };
            return new DrillDownState([], schema, ViewMode.JsonArrayTree, KeyPath: [], ActionStack: []);
        }

        // Runs exactly the oldest queued callback, so a test decides when each step happens.
        public void RunNext()
        {
            if (!_queued.TryDequeue(out Action? callback))
            {
                throw new InvalidOperationException("No UI callback is queued.");
            }

            callback();
        }

        public void RunQueued()
        {
            while (_queued.TryDequeue(out Action? callback))
            {
                callback();
            }
        }

        public void Dispose()
        {
            Manager.Dispose();
            foreach (CancellationTokenSource fileSession in _fileSessions)
            {
                fileSession.Dispose();
            }

            foreach (View view in SwappedViews)
            {
                view.Dispose();
            }
        }

        private void Dispatch(Action callback)
        {
            if (RunsInline)
            {
                callback();
                return;
            }

            _queued.Enqueue(callback);
        }

        // The awaited dispatch: queued like any other callback, or held when HoldsAwaitedDispatch is set.
        private Task DispatchAsync(Action callback)
        {
            if (HoldsAwaitedDispatch)
            {
                _awaitedDispatch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                return _awaitedDispatch.Task;
            }

            return TestUiDispatch.Through(Dispatch)(callback);
        }

        private void ShowError(string message)
        {
            if (ShowErrorFailure is not null)
            {
                throw ShowErrorFailure;
            }

            Errors.Add(message);
        }
    }
}

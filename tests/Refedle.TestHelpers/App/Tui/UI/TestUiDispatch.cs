namespace Refedle.TestHelpers.App.Tui.UI;

/// <summary>
/// Dispatchers for the awaited UI-thread hop: <see cref="Inline"/> runs the action at once,
/// and <see cref="Through"/> queues the action and completes its task after it runs. Exceptions
/// from the action fault that task, so an awaited UI hop is driven by the test.
/// </summary>
internal static class TestUiDispatch
{
    /// <summary>Runs the action on the calling thread; an exception from it propagates to the caller.</summary>
    internal static Task Inline(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Returns a dispatcher that hands a run-then-complete callback to <paramref name="dispatch"/>.
    /// An action exception faults the returned task; an exception from <paramref name="dispatch"/>
    /// itself propagates to the caller.
    /// </summary>
    internal static Func<Action, Task> Through(Action<Action> dispatch) => action =>
    {
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatch(() =>
        {
            try
            {
                action();
                completion.SetResult();
            }
#pragma warning disable CA1031 // The awaited dispatch must preserve every callback failure in its task.
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
#pragma warning restore CA1031
        });
        return completion.Task;
    };
}

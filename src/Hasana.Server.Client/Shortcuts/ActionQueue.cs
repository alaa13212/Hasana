namespace Hasana.Server.Client.Shortcuts;

/// <summary>Runs the actions of keys one at a time, in the order they were pressed.</summary>
internal sealed class ActionQueue
{
    private Task _last = Task.CompletedTask;

    /// <summary>Runs <paramref name="act" /> once every action before it has ended, however it ended.</summary>
    public Task RunAsync(Func<Task> act) => _last = RunAfterAsync(_last, act);

    private static async Task RunAfterAsync(Task before, Func<Task> act)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        await act();
    }
}

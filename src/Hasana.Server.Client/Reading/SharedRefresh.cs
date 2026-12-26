namespace Hasana.Server.Client.Reading;

/// <summary>Runs <paramref name="refresh" /> so that those who ask for it at about the same time share a run, which always begins after they asked.</summary>
public sealed class SharedRefresh(Func<Task> refresh, IEarlyAnswers answers, TimeProvider clock)
{
    /// <summary>How long after a change a live update waits for the one who made the change to refresh.</summary>
    public static readonly TimeSpan SETTLING = TimeSpan.FromMilliseconds(100);

    /// <summary>How long a live update waits for a change under way.</summary>
    public static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(5);

    private Task? _running;
    private Task? _next;
    private long _begunCount;
    private bool _isStopped;

    /// <summary>Refreshes at once, or after the run under way, together with everyone else who asks meanwhile.</summary>
    public Task AskAsync()
    {
        if (_isStopped)
            return Task.CompletedTask;

        if (_next is { } next)
            return next;

        return _running is { } running ? _next = FollowAsync(running) : BeginAsync();
    }

    /// <summary>Refreshes for a live update; one that arrives during a change made here leaves it to the refresh after that change, if one follows.</summary>
    public async Task HearAsync()
    {
        long heardAt = _begunCount;
        Task change = answers.WhenChangedAsync();
        if (!change.IsCompleted)
        {
            await Task.WhenAny(change, Task.Delay(PATIENCE, clock));
            await Task.Delay(SETTLING, clock);
        }

        if (_begunCount == heardAt)
            await AskAsync();
        else if (_running is { } running)
            await running;
    }

    /// <summary>Begins no other run.</summary>
    public void Stop() => _isStopped = true;

    private async Task BeginAsync()
    {
        _begunCount++;
        Task run = refresh();
        _running = run;
        try
        {
            await run;
        }
        finally
        {
            if (_running == run)
                _running = null;
        }
    }

    private async Task FollowAsync(Task running)
    {
        await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        _next = null;
        if (!_isStopped)
            await BeginAsync();
    }
}

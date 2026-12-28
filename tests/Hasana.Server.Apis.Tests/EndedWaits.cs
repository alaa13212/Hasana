namespace Hasana.Server.Apis.Tests;

/// <summary>A clock whose timers run out only when a test ends them, whatever their length.</summary>
internal sealed class EndedWaits : TimeProvider
{
    private readonly Lock _lock = new();
    private readonly HashSet<Timer> _pending = [];

    /// <summary>Runs out every timer that is set now.</summary>
    public void End()
    {
        Timer[] ended;
        lock (_lock)
        {
            ended = _pending.ToArray();
            _pending.Clear();
        }

        foreach (Timer timer in ended)
            timer.RunOut();
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Timer timer = new(this, () => callback(state));
        timer.Change(dueTime, period);
        return timer;
    }

    private sealed class Timer(EndedWaits clock, Action runOut) : ITimer
    {
        public void RunOut() => runOut();

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (clock._lock)
                return dueTime == Timeout.InfiniteTimeSpan ? clock._pending.Remove(this) : clock._pending.Add(this);
        }

        public void Dispose() => Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

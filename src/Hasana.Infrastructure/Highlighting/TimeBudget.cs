using System.Diagnostics;

namespace Hasana.Infrastructure.Highlighting;

/// <summary>The time several steps share, which runs from its creation.</summary>
internal sealed class TimeBudget(TimeSpan limit)
{
    private readonly long _started = Stopwatch.GetTimestamp();
    private TimeSpan _paused;

    /// <summary>The time left; zero when it is over.</summary>
    public TimeSpan Left
    {
        get
        {
            TimeSpan left = limit + _paused - Stopwatch.GetElapsedTime(_started);
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>Does <paramref name="step" /> without taking from the time left.</summary>
    public async Task PauseForAsync(Func<Task> step)
    {
        long started = Stopwatch.GetTimestamp();
        await step();
        _paused += Stopwatch.GetElapsedTime(started);
    }
}

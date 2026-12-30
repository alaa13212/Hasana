using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>A clock the test moves, which records how long each timer asked of it was first to wait.</summary>
internal sealed class WaitsClock(DateTimeOffset now) : FakeTimeProvider(now)
{
    private readonly List<TimeSpan> _waits = new();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (_waits)
            _waits.Add(dueTime);

        return base.CreateTimer(callback, state, dueTime, period);
    }

    /// <summary>The waits asked for between <paramref name="shortest" /> and <paramref name="longest" />.</summary>
    public IReadOnlyList<TimeSpan> WaitsWithin(TimeSpan shortest, TimeSpan longest)
    {
        lock (_waits)
            return _waits.Where(wait => wait >= shortest && wait <= longest).ToList();
    }
}

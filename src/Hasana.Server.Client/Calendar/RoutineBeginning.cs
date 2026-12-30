namespace Hasana.Server.Client.Calendar;

/// <summary>Runs <paramref name="read" /> soon after a person's Daily routine begins, in each browser at a moment of its own.</summary>
public sealed class RoutineBeginning(TimeProvider clock, Func<Task> read) : IDisposable
{
    /// <summary>How much later than the beginning it runs at the latest.</summary>
    private static readonly TimeSpan SPREAD = TimeSpan.FromSeconds(20);

    private ITimer? _timer;

    public void Dispose() => _timer?.Dispose();

    /// <summary>Awaits the beginning after <paramref name="wait" /> in place of the one awaited before; none when null.</summary>
    public void Await(TimeSpan? wait)
    {
        _timer?.Dispose();
        _timer = wait is { } time ? clock.CreateTimer(_ => read(), null, time + SPREAD * Random.Shared.NextDouble(), Timeout.InfiniteTimeSpan) : null;
    }
}

using System.Diagnostics;

namespace Hasana.Infrastructure.Highlighting;

/// <summary>The time several steps share, which runs from its creation.</summary>
internal sealed class TimeBudget(TimeSpan limit)
{
    private readonly long _started = Stopwatch.GetTimestamp();

    /// <summary>The time left; zero when it is over.</summary>
    public TimeSpan Left
    {
        get
        {
            TimeSpan left = limit - Stopwatch.GetElapsedTime(_started);
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }
}

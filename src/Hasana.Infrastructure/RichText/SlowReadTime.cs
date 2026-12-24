namespace Hasana.Infrastructure.RichText;

/// <summary>The time the texts of one request that take much work to read have together.</summary>
internal sealed class SlowReadTime(TimeSpan limit, TimeProvider clock)
{
    private TimeSpan _left = limit;

    /// <summary>Runs <paramref name="read" /> with a token that is cancelled once no time is left, or with <paramref name="cancellationToken" />, and takes off the time it lasted.</summary>
    public void Spend(Action<CancellationToken> read, CancellationToken cancellationToken)
    {
        long started = clock.GetTimestamp();
        using CancellationTokenSource limit = new(_left > TimeSpan.Zero ? _left : TimeSpan.Zero, clock);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        read(stop.Token);
        _left -= clock.GetElapsedTime(started);
    }
}

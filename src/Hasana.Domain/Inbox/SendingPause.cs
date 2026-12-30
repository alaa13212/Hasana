namespace Hasana.Domain.Inbox;

/// <summary>How long to wait before sending again what the other end had trouble with.</summary>
public static class SendingPause
{
    private static readonly TimeSpan LONGEST = TimeSpan.FromMinutes(15);

    /// <summary>The wait after <paramref name="failures" /> earlier failures and one more: a minute, then twice as long each time up to <see cref="LONGEST" />, and never less than was <paramref name="asked" /> for.</summary>
    public static TimeSpan After(int failures, TimeSpan? asked)
    {
        TimeSpan pause = TimeSpan.FromMinutes(Math.Min(Math.Pow(2, failures), LONGEST.TotalMinutes));
        return asked > pause ? asked.Value : pause;
    }
}

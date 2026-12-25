namespace Hasana.Domain.Inbox;

/// <summary>How long notices wait before a Notice channel sends them.</summary>
public static class NoticeWait
{
    /// <summary>How long one notice waits, and how long no other may join several that go as one message before they are sent.</summary>
    public static readonly TimeSpan QUIET = TimeSpan.FromMinutes(1);

    /// <summary>The longest the first of several notices that go as one message waits for others.</summary>
    public static readonly TimeSpan LONGEST = TimeSpan.FromMinutes(5);

    /// <summary>When the wait of notices that go as one message ends, which were handed to the channel at <paramref name="queued" />, one or more times.</summary>
    public static DateTimeOffset EndOf(IReadOnlyCollection<DateTimeOffset> queued)
    {
        DateTimeOffset quiet = queued.Max() + QUIET;
        DateTimeOffset longest = queued.Min() + LONGEST;
        return quiet < longest ? quiet : longest;
    }
}

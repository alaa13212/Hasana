using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Apis.LiveUpdates;

/// <summary>The live updates this container sent; with Redis set, others send some that it does not know of.</summary>
internal sealed class RecentChanges(LiveUpdateSettings settings, TimeProvider clock) : IRecentChanges
{
    private const int MAX_KEPT = 10_000;

    private static readonly TimeSpan KEPT = TimeSpan.FromMinutes(5);

    /// <summary>The longest that a message of a connection still open is on its way.</summary>
    private static readonly TimeSpan LONGEST_TRAVEL = TimeSpan.FromSeconds(30);

    private readonly Dictionary<LiveItem, long> _lastSent = new();
    private readonly Queue<(LiveItem Item, long SentAt)> _sent = new();

    /// <summary>The time since which every live update sent is kept.</summary>
    private long _knownSince = clock.GetTimestamp();

    public void Remember(IReadOnlyList<LiveItem> items)
    {
        if (settings.RedisAddress is not null)
            return;

        long now = clock.GetTimestamp();
        lock (_sent)
        {
            foreach (LiveItem item in items)
            {
                _sent.Enqueue((item, now));
                _lastSent[item] = now;
            }

            while (_sent.TryPeek(out (LiveItem Item, long SentAt) oldest) && (_sent.Count > MAX_KEPT || clock.GetElapsedTime(oldest.SentAt, now) > KEPT))
                ForgetOldest();
        }
    }

    public IReadOnlyList<LiveItem> NamedWithin(TimeSpan period, IReadOnlyCollection<LiveItem> items)
    {
        if (settings.RedisAddress is not null || period > KEPT)
            return items.ToList();

        TimeSpan reach = (period > TimeSpan.Zero ? period : TimeSpan.Zero) + LONGEST_TRAVEL;
        lock (_sent)
        {
            return clock.GetElapsedTime(_knownSince) <= reach
                ? items.ToList()
                : items.Where(item => _lastSent.TryGetValue(item, out long sentAt) && clock.GetElapsedTime(sentAt) <= reach).ToList();
        }
    }

    private void ForgetOldest()
    {
        (LiveItem item, long sentAt) = _sent.Dequeue();
        _knownSince = sentAt;
        if (_lastSent.TryGetValue(item, out long lastSentAt) && lastSentAt == sentAt)
            _lastSent.Remove(item);
    }
}

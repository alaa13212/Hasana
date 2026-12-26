using Hasana.Application.LiveUpdates;
using Hasana.Server.Apis.LiveUpdates;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

public sealed class RecentChangesTests
{
    private static readonly LiveItem SKETCH = new(LiveItemKind.Task, 1);
    private static readonly LiveItem INK = new(LiveItemKind.Task, 2);
    private static readonly LiveItem[] BOTH = [SKETCH, INK];

    private readonly FakeTimeProvider _clock = new();

    [Fact]
    public void Only_what_was_named_within_the_period_is_answered()
    {
        RecentChanges recent = StartLongAgo(redisAddress: null);
        recent.Remember([SKETCH]);
        _clock.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal([SKETCH], recent.NamedWithin(TimeSpan.FromMinutes(2), BOTH));
        Assert.Empty(recent.NamedWithin(TimeSpan.FromMinutes(1), BOTH));
    }

    [Fact]
    public void An_item_named_twice_counts_by_the_last_time()
    {
        RecentChanges recent = StartLongAgo(redisAddress: null);
        recent.Remember([SKETCH]);
        _clock.Advance(TimeSpan.FromMinutes(4));
        recent.Remember([SKETCH]);
        _clock.Advance(TimeSpan.FromMinutes(2));
        recent.Remember([new LiveItem(LiveItemKind.Task, 3)]);

        Assert.Equal([SKETCH], recent.NamedWithin(TimeSpan.FromMinutes(2), BOTH));
    }

    [Fact]
    public void An_item_named_twice_at_the_same_moment_is_forgotten_once()
    {
        RecentChanges recent = StartLongAgo(redisAddress: null);
        recent.Remember([SKETCH, SKETCH]);
        _clock.Advance(TimeSpan.FromHours(1));

        recent.Remember([INK]);

        Assert.Equal([INK], recent.NamedWithin(TimeSpan.Zero, BOTH));
    }

    [Fact]
    public void Every_item_is_answered_when_a_live_update_may_have_been_missed()
    {
        TimeSpan minute = TimeSpan.FromMinutes(1);

        Assert.Equal(BOTH, new RecentChanges(new LiveUpdateSettings(null), _clock).NamedWithin(minute, BOTH));
        Assert.Equal(BOTH, StartLongAgo("redis:6379").NamedWithin(minute, BOTH));
        Assert.Equal(BOTH, StartLongAgo(redisAddress: null).NamedWithin(TimeSpan.FromHours(1), BOTH));
    }

    [Fact]
    public void Every_item_is_answered_once_more_was_named_than_is_kept()
    {
        RecentChanges recent = StartLongAgo(redisAddress: null);

        recent.Remember(Enumerable.Range(10, 20_000).Select(id => new LiveItem(LiveItemKind.Task, id)).ToArray());

        Assert.Equal(BOTH, recent.NamedWithin(TimeSpan.Zero, BOTH));
    }

    private RecentChanges StartLongAgo(string? redisAddress)
    {
        RecentChanges recent = new(new LiveUpdateSettings(redisAddress), _clock);
        _clock.Advance(TimeSpan.FromHours(1));
        return recent;
    }
}

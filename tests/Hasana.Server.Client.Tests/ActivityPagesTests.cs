using Hasana.Application.Activity;
using Hasana.Domain.Activity;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

public sealed class ActivityPagesTests
{
    private const int PAGE_SIZE = 20;
    private static readonly DateTimeOffset NOW = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly List<Entry> _entries = Enumerable.Range(0, 3 * PAGE_SIZE).Select(age => new Entry(1_000 - age, NOW.AddMinutes(-age))).ToList();
    private TaskCompletionSource? _gate;

    [Fact]
    public async Task An_earlier_page_joined_on_while_all_is_read_again_stays()
    {
        ActivityPages<Entry> pages = new(ReadPageAsync);
        pages.StartFrom(await ReadPageAsync(null, null, Ct));
        await pages.ReadNextAsync();
        TaskCompletionSource gate = _gate = new TaskCompletionSource();
        Task again = pages.ReadAgainAsync(Ct);
        _gate = null;

        await pages.ReadNextAsync();
        gate.SetResult();
        await again;

        Assert.Equal(_entries, pages.Read!.Items);
    }

    /// <summary>Reads the entries before <paramref name="before" />, a page of them or all back to <paramref name="backTo" />, once the gate that stood at the call opens.</summary>
    private async Task<ActivityPage<Entry>> ReadPageAsync(ActivityPlace? before, DateTimeOffset? backTo, CancellationToken cancellationToken)
    {
        if (_gate is { } gate)
            await gate.Task.WaitAsync(cancellationToken);

        List<Entry> earlier = _entries.Where(entry => before is null || entry.At < before.At).ToList();
        int count = Math.Max(PAGE_SIZE, earlier.Count(entry => entry.At >= backTo));
        return new ActivityPage<Entry>(earlier.Take(count).ToList(), earlier.Count > count);
    }

    private sealed record Entry(long Id, DateTimeOffset At) : IActivityEntry;
}

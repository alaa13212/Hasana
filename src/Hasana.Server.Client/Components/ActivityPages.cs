using Hasana.Application.Activity;
using Hasana.Domain.Activity;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>The pages read so far of an item's own changes, whose earlier ones <paramref name="readPage" /> reads.</summary>
/// <param name="readPage">Reads the page of the entries before a place, or the newest page for null, back to a time if one is given.</param>
/// <param name="reachesBackTo">The time that the pages read are to reach back to; null for none.</param>
public sealed class ActivityPages<TEntry>(Func<ActivityPlace?, DateTimeOffset?, CancellationToken, Task<ActivityPage<TEntry>>> readPage, Func<DateTimeOffset?>? reachesBackTo = null) where TEntry : IActivityEntry
{
    /// <summary>How many reads of an earlier page are under way.</summary>
    private int _readCount;

    /// <summary>Counts the times that the pages were started anew.</summary>
    private int _start;

    /// <summary>How far back the pages asked for beyond the newest reached; null while none are read.</summary>
    private DateTimeOffset? _askedBackTo;

    /// <summary>The last read of the earlier pages that <see cref="RenewAsync" /> made.</summary>
    private Task _renewing = Task.CompletedTask;

    /// <summary>What was read, as one page; null while nothing is.</summary>
    public ActivityPage<TEntry>? Read { get; private set; }

    /// <summary>Whether pages beyond the newest were asked for.</summary>
    public bool IsAsked => _readCount > 0 || _askedBackTo is not null;

    /// <summary>Whether entries made after the time to reach back to may not have been read yet.</summary>
    public bool IsShort => IsShortOf(Read);

    /// <summary>Whether <see cref="ReadBackAsync" /> is under way.</summary>
    public bool IsReadingBack { get; private set; }

    /// <summary>Has <paramref name="newest" /> stand for the pages read, with none asked for beyond it.</summary>
    public void StartFrom(ActivityPage<TEntry>? newest)
    {
        _start++;
        (Read, _readCount, _askedBackTo) = (newest, 0, null);
    }

    /// <summary>Reads the page after those read.</summary>
    public Task ReadNextAsync() => ReadOnAsync(null);

    /// <summary>Reads on, in one page, to the time to reach back to, or as near to it as that page may come.</summary>
    public async Task ReadBackAsync()
    {
        if (IsReadingBack || !IsShort)
            return;

        IsReadingBack = true;
        try
        {
            await ReadOnAsync(reachesBackTo?.Invoke());
        }
        finally
        {
            IsReadingBack = false;
        }
    }

    /// <summary>Reads all that was read again, in one page, and once more when an earlier page was joined on meanwhile.</summary>
    public async Task ReadAgainAsync(CancellationToken cancellationToken)
    {
        int start = _start;
        DateTimeOffset? backTo;
        ActivityPage<TEntry> read;
        do
        {
            backTo = _askedBackTo;
            read = await readPage(null, backTo, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (start != _start)
                return;
        }
        while (backTo != _askedBackTo);

        (Read, _askedBackTo) = (read, EarlierOf(backTo, PlaceAfter(read)?.At));
    }

    /// <summary>
    ///     Has <paramref name="newest" /> take the place of the newest entries at once and reads the earlier ones again, in one page that reaches as far back as those asked for and the time to reach
    ///     back to. When that fails, only <paramref name="newest" /> is left.
    /// </summary>
    public Task RenewAsync(ActivityPage<TEntry> newest) => _renewing = RenewEarlierAsync(newest);

    private static ActivityPlace? PlaceAfter(ActivityPage<TEntry>? read) => read is { Items: [.., { } earliest] } ? ActivityPlace.Of(earliest) : null;

    private static DateTimeOffset? EarlierOf(DateTimeOffset? one, DateTimeOffset? other) => one < other ? one : other ?? one;

    private async Task RenewEarlierAsync(ActivityPage<TEntry> newest)
    {
        ActivityPlace? place = PlaceAfter(newest);
        if (!newest.HasMore || place is null || !(IsShortOf(newest) || place.At >= _askedBackTo))
        {
            Read = newest;
            return;
        }

        ActivityPage<TEntry> shown = Read = WithEarlierOf(Read, newest);
        ActivityPage<TEntry> renewed = newest;
        try
        {
            renewed = newest.Then(await readPage(place, EarlierOf(_askedBackTo, reachesBackTo?.Invoke()), CancellationToken.None));
        }
        catch (Exception exception) when (exception.IsUnansweredCall())
        {
        }

        if (ReferenceEquals(Read, shown))
            Read = renewed;
    }

    /// <summary><paramref name="newest" /> with the entries of <paramref name="read" /> that come right after it; alone when there may be others between.</summary>
    private static ActivityPage<TEntry> WithEarlierOf(ActivityPage<TEntry>? read, ActivityPage<TEntry> newest)
    {
        List<TEntry> earlier = (read?.Items ?? []).SkipWhile(entry => entry.Id != newest.Items[^1].Id).Skip(1).ToList();
        return earlier.Count == 0 ? newest : newest.Then(new ActivityPage<TEntry>(earlier, read!.HasMore));
    }

    /// <summary>Reads the page after those read, back to <paramref name="backTo" /> if given, and does so anew when they were read again meanwhile.</summary>
    private async Task ReadOnAsync(DateTimeOffset? backTo)
    {
        int start = _start;
        _readCount++;
        try
        {
            bool isRead = false;
            while (!isRead && start == _start)
                isRead = await TryReadOnAsync(backTo);
        }
        finally
        {
            if (start == _start)
                _readCount--;
        }
    }

    /// <summary>Whether the page after those read could be joined on, or is not wanted any more.</summary>
    private async Task<bool> TryReadOnAsync(DateTimeOffset? backTo)
    {
        await _renewing;
        if (backTo is not null && !IsShort)
            return true;

        ActivityPage<TEntry>? before = Read;
        int start = _start;
        ActivityPage<TEntry> next = await readPage(PlaceAfter(before), backTo, CancellationToken.None);
        if (start != _start || !ReferenceEquals(Read, before))
            return before is null;

        Read = before is null ? next : before.Then(next);
        _askedBackTo = EarlierOf(_askedBackTo, PlaceAfter(Read)?.At);
        return true;
    }

    private bool IsShortOf(ActivityPage<TEntry>? read) => read is { HasMore: true, Items: [.., { } earliest] } && earliest.At > reachesBackTo?.Invoke();
}

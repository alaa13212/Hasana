using Hasana.Application.Activity;
using Hasana.Domain.Activity;

namespace Hasana.Server.Client.Components;

/// <summary>The pages read so far of an item's own changes, whose earlier ones <paramref name="readPage" /> reads.</summary>
/// <param name="readPage">Reads the page of the entries before a place, or the newest page for null.</param>
/// <param name="reachesBackTo">The time that the pages read are to reach back to; null for none.</param>
public sealed class ActivityPages<TEntry>(Func<ActivityPlace?, CancellationToken, Task<ActivityPage<TEntry>>> readPage, Func<DateTimeOffset?>? reachesBackTo = null) where TEntry : IActivityEntry
{
    private int _askedCount;

    /// <summary>What was read, as one page; null while nothing is.</summary>
    public ActivityPage<TEntry>? Read { get; private set; }

    /// <summary>Whether pages beyond the newest were asked for.</summary>
    public bool IsAsked => _askedCount > 0;

    /// <summary>Whether entries made after the time to reach back to may not have been read yet.</summary>
    public bool IsShort => IsShortOf(Read);

    /// <summary>Has <paramref name="newest" /> stand for the pages read, with none asked for beyond it.</summary>
    public void StartFrom(ActivityPage<TEntry>? newest) => (Read, _askedCount) = (newest, 0);

    /// <summary>Reads the page after those read, and leaves them alone when they were read again meanwhile.</summary>
    public async Task ReadNextAsync()
    {
        _askedCount++;
        ActivityPage<TEntry>? before = Read;
        ActivityPage<TEntry> next;
        try
        {
            next = await readPage(PlaceAfter(before), CancellationToken.None);
        }
        catch
        {
            _askedCount = Math.Max(_askedCount - 1, 0);
            throw;
        }

        if (ReferenceEquals(Read, before) && _askedCount > 0)
            Read = Join(before, next);
    }

    /// <summary>Reads as many pages again as were asked for beyond <paramref name="newest" />, and as many more as reach back far enough.</summary>
    public async Task ReadAgainAsync(ActivityPage<TEntry>? newest, CancellationToken cancellationToken)
    {
        ActivityPage<TEntry>? read = newest;
        for (int count = 0; read is not { HasMore: false } && (count < _askedCount || IsShortOf(read)); count++)
            read = Join(read, await readPage(PlaceAfter(read), cancellationToken));

        cancellationToken.ThrowIfCancellationRequested();
        Read = read;
    }

    private static ActivityPlace? PlaceAfter(ActivityPage<TEntry>? read) => read is { Items: [.., { } earliest] } ? ActivityPlace.Of(earliest) : null;

    private static ActivityPage<TEntry> Join(ActivityPage<TEntry>? read, ActivityPage<TEntry> next) => read is null ? next : read.Then(next);

    private bool IsShortOf(ActivityPage<TEntry>? read) => read is { HasMore: true, Items: [.., { } earliest] } && earliest.At > reachesBackTo?.Invoke();
}

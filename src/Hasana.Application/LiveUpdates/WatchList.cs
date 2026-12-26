namespace Hasana.Application.LiveUpdates;

/// <summary>Items a browser asks to watch in one message.</summary>
/// <param name="Items">The items, each <see cref="LiveItem.IsWatchedInLists" />, at most <see cref="LiveUpdateMessages.MAX_ITEMS" />.</param>
/// <param name="ReadAgo">How long ago the browser began to read what it shows of them; null when it shows nothing of them yet.</param>
public sealed record WatchList(IReadOnlyList<LiveItem> Items, TimeSpan? ReadAgo);

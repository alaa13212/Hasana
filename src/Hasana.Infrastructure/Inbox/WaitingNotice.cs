using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>A notice that waits in a Notice channel: the id the channel knows it by, its Inbox item and when the channel got it.</summary>
internal sealed record WaitingNotice(long Id, InboxItem Item, DateTimeOffset QueuedAt)
{
    /// <summary>What the item has in common with those it can go with as one message with a count; null for one that has no such others.</summary>
    public SharedMessageKey? Key { get; } = SharedMessageKey.Of(Item);

    /// <summary>Whether it is about the same task as <paramref name="other" />, or is that one.</summary>
    public bool IsAboutTaskOf(WaitingNotice other) => Id == other.Id || Item.TaskId is not null && Item.TaskId == other.Item.TaskId;

    /// <summary>Whether it can go with <paramref name="other" /> as one message with a count.</summary>
    public bool SharesKeyWith(WaitingNotice other) => Key is not null && Key == other.Key;
}

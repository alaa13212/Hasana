using Hasana.Domain.Inbox;
using Hasana.Domain.People;

namespace Hasana.Application.Inbox;

/// <summary>
///     A notice as one person gets it, with the Inbox item that records it, which is saved with the change that produced the notice, and what else the change told them
///     of the task, as items kept behind that one, which a channel saves when it takes the notice on.
/// </summary>
public sealed record DeliveredNotice(Notice Notice, Person Recipient, InboxItem Item, IReadOnlyList<InboxItem> Behind)
{
    /// <summary>The first of <paramref name="notices" />, of one change and task, as <paramref name="recipient" /> gets it, with the others behind it.</summary>
    public static DeliveredNotice Of(Person recipient, IReadOnlyList<Notice> notices)
    {
        InboxItem item = InboxItem.Of(notices[0], recipient.Id);
        return new DeliveredNotice(notices[0], recipient, item, notices.Skip(1).Select(other => InboxItem.Behind(item, other)).ToList());
    }

    /// <summary>The notice in <paramref name="earlier" />, an item that told of the same task before and now tells it instead, with what stands behind it.</summary>
    public DeliveredNotice In(InboxItem earlier)
    {
        earlier.ChangeTo(Notice);
        earlier.CauseId = Item.CauseId;
        foreach (InboxItem behind in Behind)
            behind.InFront = earlier;

        return this with { Item = earlier };
    }
}

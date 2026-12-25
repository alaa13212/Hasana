using Hasana.Application.Inbox;
using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.Inbox;

/// <summary>
///     What a Notice channel sends for one or more Inbox items, in their recipient's <paramref name="Language" />: its <paramref name="Text" />, the ids of the items in the
///     Inbox, the one it opens with first, and what they have in common.
/// </summary>
internal sealed record NoticeMessage(Language Language, MessageText Text, IReadOnlyList<long> ItemIds, NoticeMessageKind Kind)
{
    /// <summary>The path that opens the message in the Inbox.</summary>
    public string Path => Kind switch
    {
        NoticeMessageKind.Single => InboxLink.PathOfMessage(ItemIds),
        NoticeMessageKind.InboxGroup => InboxLink.PathOfGroup(ItemIds),
        NoticeMessageKind.MovedDueDates => InboxLink.PathOf(InboxView.All),
        _ => throw new InvalidOperationException($"No path opens a message of kind {Kind}."),
    };

    /// <summary>The message in which the first of <paramref name="told" />, all about one task, speaks for the others.</summary>
    public static NoticeMessage Lead(IReadOnlyList<ToldItem> told, MessageText text) =>
        new(told[0].Item.Recipient.Language, text, IdsOf(told), NoticeMessageKind.Single);

    /// <summary>The message that counts <paramref name="told" />, all of one Inbox group or moved by one change.</summary>
    public static NoticeMessage Count(IReadOnlyList<ToldItem> told, MessageText text) =>
        new(told[0].Item.Recipient.Language, text, IdsOf(told), told[0].Item.GroupKey is null ? NoticeMessageKind.MovedDueDates : NoticeMessageKind.InboxGroup);

    private static long[] IdsOf(IReadOnlyList<ToldItem> told) => told.Select(item => item.ShownId).ToArray();
}

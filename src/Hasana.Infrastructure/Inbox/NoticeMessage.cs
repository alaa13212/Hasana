using Hasana.Application.DailyRoutines;
using Hasana.Application.Inbox;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Localisation;
using Hasana.Infrastructure.DailyRoutines;

namespace Hasana.Infrastructure.Inbox;

/// <summary>
///     What a Notice channel sends for one or more Inbox items, in their recipient's <paramref name="Language" />: its <paramref name="Text" />, the ids of the items in the
///     Inbox, the one it opens with first, and what they have in common; none for the reminder of the Daily routine, which is no notice.
/// </summary>
internal sealed record NoticeMessage(Language Language, MessageText Text, IReadOnlyList<long> ItemIds, NoticeMessageKind Kind)
{
    /// <summary>The first step left of the Daily routine; null for notices.</summary>
    public DailyRoutineStep? Step { get; private init; }

    /// <summary>When the message is of no more use to its recipient; null for one that always is.</summary>
    public DateTimeOffset? EndsAt { get; private init; }

    /// <summary>The path that opens the message: in the Inbox, or where the work of the step is.</summary>
    public string Path => Kind switch
    {
        NoticeMessageKind.Single => InboxLink.PathOfMessage(ItemIds),
        NoticeMessageKind.InboxGroup => InboxLink.PathOfGroup(ItemIds),
        NoticeMessageKind.MovedDueDates => InboxLink.PathOf(InboxView.All),
        NoticeMessageKind.DailyRoutine => DailyRoutineLink.PathOf(Step!.Value),
        _ => throw new InvalidOperationException($"No path opens a message of kind {Kind}."),
    };

    /// <summary>The message in which the first of <paramref name="told" />, all about one task, speaks for the others.</summary>
    public static NoticeMessage Lead(IReadOnlyList<ToldItem> told, MessageText text) =>
        new(told[0].Item.Recipient.Language, text, IdsOf(told), NoticeMessageKind.Single);

    /// <summary>The message that counts <paramref name="told" />, all of one Inbox group or moved by one change.</summary>
    public static NoticeMessage Count(IReadOnlyList<ToldItem> told, MessageText text) =>
        new(told[0].Item.Recipient.Language, text, IdsOf(told), told[0].Item.GroupKey is null ? NoticeMessageKind.MovedDueDates : NoticeMessageKind.InboxGroup);

    /// <summary>The reminder of a Daily routine of which <paramref name="left" /> is left, which opens the first step.</summary>
    public static NoticeMessage OfDailyRoutine(MessageText text, DailyRoutineLeft left) => new(left.Language, text, [], NoticeMessageKind.DailyRoutine) { Step = left.Steps[0], EndsAt = left.EndsAt };

    private static long[] IdsOf(IReadOnlyList<ToldItem> told) => told.Select(item => item.ShownId).ToArray();
}

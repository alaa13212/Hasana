using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Notices, or one reminder of the Daily routine, waiting in a Notice channel that go as one <paramref name="Message" />, by their ids there, and those with nothing left to tell, which are dropped with them; null when none is left to send.</summary>
internal sealed record JoinedNotices(IReadOnlyList<long> MemberIds, IReadOnlyList<long> DroppedIds, NoticeMessage? Message)
{
    /// <summary>Until when the message waits for others to join; null for one that waits for none.</summary>
    public DateTimeOffset? WaitsUntil { get; private init; }

    /// <summary>The members of <paramref name="split" /> as <paramref name="message" />, null for no members, with those dropped beside them.</summary>
    public static JoinedNotices Of(NoticeSplit split, NoticeMessage? message) => new(IdsOf(split.Members), IdsOf(split.Dropped), message)
    {
        WaitsUntil = message is null or { Kind: NoticeMessageKind.Single } ? null : NoticeWait.EndOf(split.Members.Select(notice => notice.QueuedAt).ToList()),
    };

    /// <summary>The reminder of the Daily routine with <paramref name="deliveryId" /> there as <paramref name="message" />, null when nothing is left to remind of.</summary>
    public static JoinedNotices OfDailyRoutine(long deliveryId, NoticeMessage? message) => new([deliveryId], [], message);

    private static long[] IdsOf(IReadOnlyList<WaitingNotice> notices) => notices.Select(notice => notice.Id).ToArray();
}

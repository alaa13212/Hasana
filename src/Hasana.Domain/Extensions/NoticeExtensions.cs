using Hasana.Domain.Inbox;

namespace Hasana.Domain.Extensions;

/// <summary>What each kind of notice and snooze period means.</summary>
public static class NoticeExtensions
{
    private const int THREE_HOURS = 3;
    private const int ONE_DAY = 1;
    private const int ONE_WEEK = 7;

    /// <summary>The Inbox queue a notice of this kind lands in.</summary>
    public static InboxQueue Queue(this NoticeKind kind) => kind == NoticeKind.Assigned ? InboxQueue.AssignedToMe : InboxQueue.Activity;

    /// <summary>The time an item snoozed for this period stays away.</summary>
    public static TimeSpan Duration(this SnoozePeriod period) => period switch
    {
        SnoozePeriod.ThreeHours => TimeSpan.FromHours(THREE_HOURS),
        SnoozePeriod.OneDay => TimeSpan.FromDays(ONE_DAY),
        SnoozePeriod.OneWeek => TimeSpan.FromDays(ONE_WEEK),
        _ => throw new ArgumentOutOfRangeException(nameof(period)),
    };
}

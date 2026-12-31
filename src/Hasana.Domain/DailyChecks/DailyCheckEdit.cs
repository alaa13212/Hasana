using Hasana.Domain.Extensions;

namespace Hasana.Domain.DailyChecks;

/// <summary>What a workspace admin makes of the settings of a Daily check they read.</summary>
/// <param name="Before">The settings as the admin read them.</param>
/// <param name="After">The settings as the admin wants them.</param>
public sealed record DailyCheckEdit(DailyCheckValues Before, DailyCheckValues After)
{
    /// <summary>The members the admin leaves out who were not left out before.</summary>
    public IReadOnlyList<ChannelMember> NewlyLeftOut => After.LeftOut.Except(Before.LeftOut).ToList();

    /// <summary>This edit without the Skip dates before <paramref name="today" />, except those the admin adds.</summary>
    public DailyCheckEdit From(DateOnly today) =>
        new(Before.From(today), After with { SkipDates = After.SkipDates.Where(date => date >= today || !Before.SkipDates.Contains(date)).ToArray() });

    /// <summary>Whether <paramref name="now" /> has another value than the admin read, and than they want, for a setting other than the reasons that they changed.</summary>
    public bool IsOvertakenBy(DailyCheckValues now) =>
        IsOvertaken(now, values => values.Time) || IsOvertaken(now, values => values.Language) || IsOvertaken(now, LeftOutOf) || IsOvertaken(now, LeaveEmojiOf) || IsOvertaken(now, SkipDatesOf);

    /// <summary>The settings once the admin's changes are made to <paramref name="now" />.</summary>
    public DailyCheckValues On(DailyCheckValues now) => new(Changed(now, values => values.Time), Changed(now, values => values.Language), ChangedReasons(now.Reasons))
    {
        LeftOut = Changed(now, LeftOutOf).Items,
        LeaveEmoji = Changed(now, LeaveEmojiOf).Items,
        SkipDates = Changed(now, SkipDatesOf).Items,
    };

    private static Unordered<ChannelMember> LeftOutOf(DailyCheckValues values) => new(values.LeftOut);

    private static Unordered<string> LeaveEmojiOf(DailyCheckValues values) => new(values.LeaveEmoji);

    private static Unordered<DateOnly> SkipDatesOf(DailyCheckValues values) => new(values.SkipDates);

    private bool IsOvertaken<T>(DailyCheckValues now, Func<DailyCheckValues, T> valueOf) where T : notnull =>
        !valueOf(After).Equals(valueOf(Before)) && !valueOf(now).Equals(valueOf(Before)) && !valueOf(now).Equals(valueOf(After));

    private T Changed<T>(DailyCheckValues now, Func<DailyCheckValues, T> valueOf) where T : notnull => valueOf(After).Equals(valueOf(Before)) ? valueOf(now) : valueOf(After);

    /// <summary><paramref name="now" /> with each reason the admin turned on or off as they want it.</summary>
    private MentionReason ChangedReasons(MentionReason now)
    {
        MentionReason changed = Before.Reasons ^ After.Reasons;
        return (now & ~changed) | (After.Reasons & changed);
    }
}

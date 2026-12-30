namespace Hasana.Domain.DailyChecks;

/// <summary>What a workspace admin makes of the settings of a Daily check they read.</summary>
/// <param name="Before">The settings as the admin read them.</param>
/// <param name="After">The settings as the admin wants them.</param>
public sealed record DailyCheckEdit(DailyCheckValues Before, DailyCheckValues After)
{
    /// <summary>Whether <paramref name="now" /> has another value than the admin read, and than they want, for a setting they changed; a reason to mention people, only on or off, never has.</summary>
    public bool IsOvertakenBy(DailyCheckValues now) => IsOvertaken(now, values => values.Time) || IsOvertaken(now, values => values.Language);

    /// <summary>The settings once the admin's changes are made to <paramref name="now" />.</summary>
    public DailyCheckValues On(DailyCheckValues now) => new(Changed(now, values => values.Time), Changed(now, values => values.Language)) { Reasons = ChangedReasons(now.Reasons) };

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

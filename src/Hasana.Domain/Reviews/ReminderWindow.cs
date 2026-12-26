using Hasana.Domain.Calendar;

namespace Hasana.Domain.Reviews;

/// <summary>A date near enough or past enough to remind of.</summary>
public readonly record struct ReminderWindow(DateOnly Date, bool IsLate)
{
    /// <summary>The window of <paramref name="date" /> today; null before the last working day ahead of it.</summary>
    public static ReminderWindow? Of(DateOnly date, WorkingCalendar calendar) =>
        calendar.Today < calendar.WorkingDayBefore(date) ? null : new ReminderWindow(date, calendar.Today > date);

    /// <summary>The latest date with a window today.</summary>
    public static DateOnly LatestDate(WorkingCalendar calendar) => calendar.WorkingDayAfter(calendar.Today) ?? DateOnly.MaxValue;

    /// <summary>Whether <paramref name="waited" /> still has the reminder to get, which is noted as sent.</summary>
    public bool Take(IReminded waited)
    {
        if ((IsLate ? waited.LateRemindedFor : waited.DueSoonRemindedFor) == Date)
            return false;

        if (IsLate)
            waited.LateRemindedFor = Date;
        else
            waited.DueSoonRemindedFor = Date;

        return true;
    }

    /// <summary>Whether the Author of <paramref name="round" /> still has to be told the date passed, which is noted as done.</summary>
    public bool TakeForAuthor(IAuthorReminded round)
    {
        if (!IsLate || round.AuthorLateRemindedFor == Date)
            return false;

        round.AuthorLateRemindedFor = Date;
        return true;
    }
}

using Hasana.Domain.Calendar;

namespace Hasana.Domain.Reviews;

/// <summary>The date a verdict or decision is wanted by, and how many working days it allows.</summary>
public readonly record struct ReviewDue(DateOnly Date, int WorkingDays)
{
    /// <summary>How many working days a Review due date allows when the Author names none.</summary>
    public const int DEFAULT_WORKING_DAYS = 2;

    /// <summary>The fewest working days a date that is given again allows.</summary>
    public const int LEAST_WORKING_DAYS_AGAIN = 1;

    /// <summary>The date <paramref name="workingDays" /> working days from today.</summary>
    public static ReviewDue In(WorkingCalendar calendar, int workingDays) => new(calendar.AddWorkingDays(calendar.Today, workingDays), workingDays);

    /// <summary>The date of <paramref name="span" />, allowing the working days since it started.</summary>
    public static ReviewDue On(WorkingCalendar calendar, (DateTimeOffset StartedAt, DateOnly Date) span) =>
        new(span.Date, calendar.WorkingDaysBetween(calendar.DayOf(span.StartedAt), span.Date));

    /// <summary>As many working days as <paramref name="workingDays" /> again from today, at least <see cref="LEAST_WORKING_DAYS_AGAIN" />.</summary>
    public static ReviewDue Again(WorkingCalendar calendar, int workingDays) => In(calendar, Math.Max(LEAST_WORKING_DAYS_AGAIN, workingDays));
}

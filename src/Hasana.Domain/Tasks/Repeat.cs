using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Calendar;

namespace Hasana.Domain.Tasks;

/// <summary>The pattern that dates a task's next copy, with the date it last gave.</summary>
[ComplexType]
public sealed class Repeat
{
    private const int MONTHS_IN_YEAR = 12;
    private const int LAST_WEEK_OF_MONTH = 5;

    public RepeatKind Kind { get; set; }

    /// <summary>What <see cref="Interval" /> counts for a custom Repeat; <see cref="RepeatUnit.Day" /> for every other.</summary>
    public RepeatUnit Unit { get; set; }

    /// <summary>How many days, weeks, months or years pass between copies; 1 where the kind has no interval.</summary>
    public int Interval { get; set; } = 1;

    /// <summary>The weekdays a weekly pattern falls on; none for a pattern that has no weekdays.</summary>
    public DayOfWeek[] Weekdays { get; set; } = [];

    /// <summary>The day of the month a monthly or yearly pattern falls on, or the week of the month (5 for the last) of a weekday-of-month pattern; 0 where the kind has none.</summary>
    public int Anchor { get; set; }

    /// <summary>The date the pattern last gave: the Due date when the Repeat was set, then the Due date of each copy.</summary>
    public DateOnly ScheduledDate { get; set; }

    /// <summary>The id of the person who first set the Repeat, kept across changes of its pattern and by every copy.</summary>
    public long? StartedById { get; set; }

    /// <summary>The pattern as a person chose it.</summary>
    [NotMapped]
    public RepeatPattern Pattern => new(Kind, Unit, Interval, Weekdays);

    /// <summary>A Repeat of <paramref name="pattern" /> whose first date was <paramref name="scheduled" />.</summary>
    public static Repeat Start(RepeatPattern pattern, DateOnly scheduled)
    {
        bool isCustom = pattern.Kind == RepeatKind.Custom;
        Repeat repeat = new()
        {
            Kind = pattern.Kind,
            Unit = isCustom ? pattern.Unit : RepeatUnit.Day,
            Interval = pattern.HasInterval ? pattern.Interval : 1,
            Weekdays = pattern.ShouldHaveWeekdays ? pattern.Weekdays.Distinct().Order().ToArray() : [],
            ScheduledDate = scheduled,
        };
        repeat.Anchor = repeat.AnchorOf(scheduled);
        return repeat;
    }

    /// <summary>Notes the person with <paramref name="personId" /> as the one who first set this Repeat, and answers it.</summary>
    public Repeat FirstSetBy(long? personId)
    {
        StartedById = personId;
        return this;
    }

    /// <summary>This Repeat changed to <paramref name="pattern" /> from <paramref name="scheduled" />, still first set by the same person.</summary>
    public Repeat ChangedTo(RepeatPattern pattern, DateOnly scheduled) => Start(pattern, scheduled).FirstSetBy(StartedById);

    /// <summary>The same Repeat once its copy is due on <paramref name="scheduled" />.</summary>
    public Repeat MovedTo(DateOnly scheduled)
    {
        Repeat moved = (Repeat)MemberwiseClone();
        moved.ScheduledDate = scheduled;
        return moved;
    }

    /// <summary>Whether <paramref name="pattern" /> is the pattern this Repeat already has.</summary>
    public bool IsSamePattern(RepeatPattern pattern)
    {
        Repeat chosen = Start(pattern, ScheduledDate);
        return (Kind, Unit, Interval) == (chosen.Kind, chosen.Unit, chosen.Interval) && Weekdays.SequenceEqual(chosen.Weekdays);
    }

    /// <summary>The Due date of the copy made when the task is completed on <paramref name="completedOn" />: the next occurrence strictly after that day.</summary>
    public DateOnly NextDate(DateOnly completedOn, WorkingCalendar calendar)
    {
        if (Kind == RepeatKind.AfterCompletion)
            return completedOn.AddDays(Interval);

        DateOnly next = After(ScheduledDate, calendar);
        while (next <= completedOn)
            next = After(next, calendar);

        return next;
    }

    private int AnchorOf(DateOnly date) => Kind switch
    {
        RepeatKind.MonthlyWeekday => Math.Min((date.Day - 1) / WorkingCalendar.DAYS_IN_WEEK + 1, LAST_WEEK_OF_MONTH),
        RepeatKind.Monthly or RepeatKind.Yearly => date.Day,
        RepeatKind.Custom when Unit is RepeatUnit.Month or RepeatUnit.Year => date.Day,
        _ => 0,
    };

    private DateOnly After(DateOnly date, WorkingCalendar calendar) => Kind switch
    {
        RepeatKind.WorkingDays => calendar.AddWorkingDays(date, 1),
        RepeatKind.Weekly => AfterWeeks(date, calendar),
        RepeatKind.Monthly => AfterMonths(date, Interval),
        RepeatKind.MonthlyWeekday => AfterMonthsOnWeekday(date),
        RepeatKind.Yearly => AfterMonths(date, MONTHS_IN_YEAR),
        RepeatKind.Custom => AfterCustom(date, calendar),
        _ => throw new InvalidOperationException($"A {Kind} Repeat has no fixed dates."),
    };

    private DateOnly AfterCustom(DateOnly date, WorkingCalendar calendar) => Unit switch
    {
        RepeatUnit.Day => date.AddDays(Interval),
        RepeatUnit.Week => AfterWeeks(date, calendar),
        RepeatUnit.Month => AfterMonths(date, Interval),
        _ => AfterMonths(date, Interval * MONTHS_IN_YEAR),
    };

    private DateOnly AfterWeeks(DateOnly date, WorkingCalendar calendar)
    {
        DateOnly weekStart = calendar.StartOfWeek(date);
        for (DateOnly day = date.AddDays(1); day < weekStart.AddDays(WorkingCalendar.DAYS_IN_WEEK); day = day.AddDays(1))
        {
            if (Weekdays.Contains(day.DayOfWeek))
                return day;
        }

        DateOnly nextStart = weekStart.AddDays(Interval * WorkingCalendar.DAYS_IN_WEEK);
        return Enumerable.Range(0, WorkingCalendar.DAYS_IN_WEEK).Select(nextStart.AddDays).First(day => Weekdays.Contains(day.DayOfWeek));
    }

    private DateOnly AfterMonths(DateOnly date, int months)
    {
        DateOnly month = new DateOnly(date.Year, date.Month, 1).AddMonths(months);
        return new DateOnly(month.Year, month.Month, Math.Min(Anchor, DateTime.DaysInMonth(month.Year, month.Month)));
    }

    private DateOnly AfterMonthsOnWeekday(DateOnly date)
    {
        DateOnly month = new DateOnly(date.Year, date.Month, 1).AddMonths(Interval);
        int daysInMonth = DateTime.DaysInMonth(month.Year, month.Month);
        int firstOfWeekday = 1 + ((int)date.DayOfWeek - (int)month.DayOfWeek + WorkingCalendar.DAYS_IN_WEEK) % WorkingCalendar.DAYS_IN_WEEK;
        int day = firstOfWeekday + (Anchor - 1) * WorkingCalendar.DAYS_IN_WEEK;
        while (day > daysInMonth)
            day -= WorkingCalendar.DAYS_IN_WEEK;

        return new DateOnly(month.Year, month.Month, day);
    }
}

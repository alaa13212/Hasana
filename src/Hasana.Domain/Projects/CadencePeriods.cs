using Hasana.Domain.Calendar;
using Hasana.Domain.Goals;

namespace Hasana.Domain.Projects;

/// <summary>The calendar periods of a Status cadence that is not off, over the organisation's Working calendar, with their due days.</summary>
public sealed class CadencePeriods
{
    private const int FORTNIGHT_DAYS = 2 * WorkingCalendar.DAYS_IN_WEEK;

    private readonly StatusCadence _cadence;
    private readonly WorkingCalendar _calendar;
    private readonly DateOnly _fortnightAnchor;
    private readonly DateOnly _setOn;

    /// <summary>The month a goal year starts, which the quarters count from.</summary>
    public int GoalYearStartMonth { get; init; } = GoalYear.DEFAULT_START_MONTH;

    /// <param name="cadence">The cadence.</param>
    /// <param name="setOn">The day the cadence was set, whose week starts the first fortnight.</param>
    /// <param name="calendar">The organisation's Working calendar.</param>
    public CadencePeriods(StatusCadence cadence, DateOnly setOn, WorkingCalendar calendar)
    {
        _cadence = cadence;
        _calendar = calendar;
        _setOn = setOn;
        _fortnightAnchor = calendar.StartOfWeek(setOn);
    }

    /// <summary>The period <paramref name="day" /> is in.</summary>
    public StatusPeriod PeriodOf(DateOnly day) => _cadence switch
    {
        StatusCadence.Quarterly => QuarterOf(day),
        StatusCadence.Monthly => MonthOf(day),
        StatusCadence.EveryTwoWeeks => FortnightOf(day),
        _ => WeekOf(day),
    };

    /// <summary>The period before <paramref name="period" />.</summary>
    public StatusPeriod Before(StatusPeriod period) => PeriodOf(period.First.AddDays(-1));

    /// <summary>The first due day on or after <paramref name="day" /> of a period that owes an update and began after <paramref name="postedOn" />, the day of the latest update; null for none.</summary>
    public DateOnly NextDueFrom(DateOnly day, DateOnly? postedOn)
    {
        StatusPeriod period = PeriodOf(day);
        while (DueDateOf(period) < day || !IsOwed(period) || postedOn >= period.First)
            period = PeriodOf(period.Last.AddDays(1));

        return DueDateOf(period);
    }

    /// <summary>The last Working day of <paramref name="period" />.</summary>
    public DateOnly DueDateOf(StatusPeriod period) => _calendar.LastWorkingDayWithin(period.First, period.Last);

    /// <summary>Whether <paramref name="period" /> owes an update: every period after the one the cadence was set in.</summary>
    public bool IsOwed(StatusPeriod period) => period.First > PeriodOf(_setOn).Last;

    private static StatusPeriod MonthOf(DateOnly day)
    {
        DateOnly first = new(day.Year, day.Month, 1);
        return new StatusPeriod(first, first.AddMonths(1).AddDays(-1));
    }

    private StatusPeriod QuarterOf(DateOnly day)
    {
        GoalPeriod quarter = GoalYear.Of(day, GoalYearStartMonth).QuarterOf(day);
        return new StatusPeriod(quarter.StartsOn, quarter.EndsOn);
    }

    private StatusPeriod FortnightOf(DateOnly day)
    {
        int fortnights = (int)Math.Floor((day.DayNumber - _fortnightAnchor.DayNumber) / (double)FORTNIGHT_DAYS);
        DateOnly first = _fortnightAnchor.AddDays(fortnights * FORTNIGHT_DAYS);
        return new StatusPeriod(first, first.AddDays(FORTNIGHT_DAYS - 1));
    }

    private StatusPeriod WeekOf(DateOnly day)
    {
        DateOnly first = _calendar.StartOfWeek(day);
        return new StatusPeriod(first, WorkingCalendar.EndOfWeek(first));
    }
}

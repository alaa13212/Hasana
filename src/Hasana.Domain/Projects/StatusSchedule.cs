using Hasana.Domain.Calendar;

namespace Hasana.Domain.Projects;

/// <summary>A Delivery project's Status cadence laid over the Working calendar: its periods, their due days and what it owes today.</summary>
public sealed class StatusSchedule
{
    private const int FORTNIGHT_DAYS = 2 * WorkingCalendar.DAYS_IN_WEEK;

    private static readonly StatusUpdateValue[] STOPPING_VALUES = [StatusUpdateValue.OnHold, StatusUpdateValue.Complete, StatusUpdateValue.Dropped];

    private readonly StatusCadence _cadence;
    private readonly WorkingCalendar _calendar;
    private readonly DateOnly _fortnightAnchor;
    private readonly DateOnly _setOn;
    private readonly StatusPeriod _setIn;

    /// <param name="cadence">The cadence, <see cref="StatusCadence.Off" /> for a project that owes nothing.</param>
    /// <param name="setAt">When the cadence was set; its period owes nothing.</param>
    /// <param name="calendar">The organisation's Working calendar.</param>
    public StatusSchedule(StatusCadence cadence, DateTimeOffset setAt, WorkingCalendar calendar)
    {
        _cadence = cadence;
        _calendar = calendar;
        _setOn = calendar.DayOf(setAt);
        _fortnightAnchor = calendar.StartOfWeek(_setOn);
        _setIn = cadence == StatusCadence.Off ? default : PeriodOf(_setOn);
    }

    /// <summary>The Status cadence of <paramref name="project" /> over <paramref name="calendar" />; a Backlog owes nothing.</summary>
    public static StatusSchedule Of(Project project, WorkingCalendar calendar) =>
        new(project.Kind == ProjectKind.Delivery ? project.StatusCadence : StatusCadence.Off, project.StatusCadenceSetAt, calendar);

    /// <summary>Whether a latest status of <paramref name="value" /> stops the cadence until a later update.</summary>
    public static bool IsStopping(StatusUpdateValue value) => STOPPING_VALUES.Contains(value);

    /// <summary>
    ///     What the project owes today after its latest update <paramref name="latest" />, null for none: the update of the latest period whose due day
    ///     has passed with nothing posted since it began, or else the update of today's period when today is its due day. Null when it owes neither.
    /// </summary>
    public StatusOwing? OwingAfter(StatusMark? latest)
    {
        if (_cadence == StatusCadence.Off || latest is { Value: var value } && IsStopping(value))
            return null;

        DateOnly today = _calendar.Today;
        DateOnly? postedOn = latest is { } mark ? _calendar.DayOf(mark.PostedAt) : null;
        StatusPeriod current = PeriodOf(today);
        StatusPeriod ended = DueDateOf(current) < today ? current : PeriodOf(current.First.AddDays(-1));
        DateOnly since = postedOn > _setOn ? postedOn.Value : _setOn;
        if (IsOwed(ended) && !(postedOn >= ended.First))
            return new StatusOwing(DueDateOf(ended), IsLate: true, since);

        if (DueDateOf(current) == today && IsOwed(current) && !(postedOn >= current.First))
            return new StatusOwing(today, IsLate: false, since);

        return null;
    }

    /// <summary>The period <paramref name="day" /> falls in; fortnights count from the week the cadence was set in.</summary>
    public StatusPeriod PeriodOf(DateOnly day) => _cadence switch
    {
        StatusCadence.Monthly => MonthOf(day),
        StatusCadence.EveryTwoWeeks => FortnightOf(day),
        _ => WeekOf(day),
    };

    /// <summary>The day an update is due in <paramref name="period" />: its last Working day.</summary>
    public DateOnly DueDateOf(StatusPeriod period)
    {
        DateOnly day = period.Last;
        while (day > period.First && !_calendar.IsWorkingDay(day))
            day = day.AddDays(-1);

        return day;
    }

    private static StatusPeriod MonthOf(DateOnly day)
    {
        DateOnly first = new(day.Year, day.Month, 1);
        return new StatusPeriod(first, first.AddMonths(1).AddDays(-1));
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

    private bool IsOwed(StatusPeriod period) => period.First > _setIn.Last;
}

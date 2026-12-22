using Hasana.Domain.Calendar;

namespace Hasana.Domain.Projects;

/// <summary>A Delivery project's Status cadence laid over the Working calendar: its periods, their due days and what it owes today.</summary>
public sealed class StatusSchedule
{
    private const int FORTNIGHT_DAYS = 2 * WorkingCalendar.DAYS_IN_WEEK;

    /// <summary>The statuses that stop the cadence until a later update, whoever gave them.</summary>
    private static readonly StatusUpdateValue[] STOPPING_VALUES = [StatusUpdateValue.OnHold, StatusUpdateValue.Dropped];

    private readonly StatusCadence _cadence;
    private readonly WorkingCalendar _calendar;
    private readonly DateOnly _fortnightAnchor;
    private readonly DateTimeOffset _setAt;
    private readonly DateOnly _setOn;
    private readonly StatusPeriod _setIn;

    /// <summary>The due day of an update missed under an earlier cadence and still owed when this one was set; null for none.</summary>
    public DateOnly? LateCarriedFor { get; init; }

    /// <summary>Whether the project was reopened in Hasana, after which an imported Complete update stops nothing.</summary>
    public bool IsReopened { get; init; }

    /// <param name="cadence">The cadence, <see cref="StatusCadence.Off" /> for a project that owes nothing.</param>
    /// <param name="setAt">When the cadence was set; its period owes nothing.</param>
    /// <param name="calendar">The organisation's Working calendar.</param>
    public StatusSchedule(StatusCadence cadence, DateTimeOffset setAt, WorkingCalendar calendar)
    {
        _cadence = cadence;
        _calendar = calendar;
        _setAt = setAt;
        _setOn = calendar.DayOf(setAt);
        _fortnightAnchor = calendar.StartOfWeek(_setOn);
        _setIn = cadence == StatusCadence.Off ? default : PeriodOf(_setOn);
    }

    /// <summary>The Status cadence of <paramref name="project" /> over <paramref name="calendar" />; a Backlog, a completed project and an archived one owe nothing.</summary>
    public static StatusSchedule Of(Project project, WorkingCalendar calendar) =>
        new(project is { Kind: ProjectKind.Delivery, IsCompleted: false, IsArchived: false } ? project.StatusCadence : StatusCadence.Off, project.StatusCadenceSetAt, calendar)
        {
            LateCarriedFor = project.StatusLateCarriedFor,
            IsReopened = project.IsReopened,
        };

    /// <summary>What the project owes today after its latest update <paramref name="latest" />, null for none; null when it owes nothing.</summary>
    public StatusOwing? OwingAfter(StatusMark? latest)
    {
        if (_cadence == StatusCadence.Off || (latest is { } last && IsStoppedBy(last)))
            return null;

        DateOnly today = _calendar.Today;
        DateOnly? postedOn = latest is { } mark ? _calendar.DayOf(mark.PostedAt) : null;
        StatusPeriod current = PeriodOf(today);
        StatusPeriod ended = DueDateOf(current) < today ? current : PeriodOf(current.First.AddDays(-1));
        DateOnly since = postedOn > _setOn ? postedOn.Value : _setOn;
        bool isDueToday = DueDateOf(current) == today && IsOwed(current) && !(postedOn >= current.First);
        if (LateCarriedFor is { } carried && !(latest?.PostedAt > _setAt))
            return new StatusOwing(carried, IsLate: true, isDueToday, carried);

        if (IsOwed(ended) && !(postedOn >= ended.First))
            return new StatusOwing(DueDateOf(ended), IsLate: true, isDueToday, since);

        return isDueToday ? new StatusOwing(today, IsLate: false, IsDueToday: true, since) : null;
    }

    /// <summary>Whether the latest update <paramref name="latest" /> stops the cadence: On hold, Dropped, or a Complete one from Asana in a project not reopened in Hasana.</summary>
    private bool IsStoppedBy(StatusMark latest) => STOPPING_VALUES.Contains(latest.Value) || (latest is { Value: StatusUpdateValue.Complete, IsImported: true } && !IsReopened);

    private StatusPeriod PeriodOf(DateOnly day) => _cadence switch
    {
        StatusCadence.Monthly => MonthOf(day),
        StatusCadence.EveryTwoWeeks => FortnightOf(day),
        _ => WeekOf(day),
    };

    private DateOnly DueDateOf(StatusPeriod period)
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

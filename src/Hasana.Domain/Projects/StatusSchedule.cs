using Hasana.Domain.Calendar;

namespace Hasana.Domain.Projects;

/// <summary>A Delivery project's Status cadence laid over the Working calendar: its periods, their due days and what it owes today.</summary>
public sealed class StatusSchedule
{
    /// <summary>The statuses that stop the cadence until a later update, whoever gave them.</summary>
    private static readonly StatusUpdateValue[] STOPPING_VALUES = [StatusUpdateValue.OnHold, StatusUpdateValue.Dropped];

    private readonly StatusCadence _cadence;
    private readonly WorkingCalendar _calendar;
    private readonly CadencePeriods _periods;
    private readonly DateTimeOffset _setAt;
    private readonly DateOnly _setOn;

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
        _periods = new CadencePeriods(cadence, _setOn, calendar);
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
        StatusPeriod current = _periods.PeriodOf(today);
        StatusPeriod ended = _periods.DueDateOf(current) < today ? current : _periods.Before(current);
        DateOnly since = postedOn > _setOn ? postedOn.Value : _setOn;
        bool isDueToday = _periods.DueDateOf(current) == today && _periods.IsOwed(current) && !(postedOn >= current.First);
        if (LateCarriedFor is { } carried && !(latest?.PostedAt > _setAt))
            return new StatusOwing(carried, IsLate: true, isDueToday, carried);

        if (_periods.IsOwed(ended) && !(postedOn >= ended.First))
            return new StatusOwing(_periods.DueDateOf(ended), IsLate: true, isDueToday, since);

        return isDueToday ? new StatusOwing(today, IsLate: false, IsDueToday: true, since) : null;
    }

    /// <summary>The day the project's next update is due after its latest update <paramref name="latest" />, null for none: the missed one while it is late; null when none is coming.</summary>
    public StatusDue? NextAfter(StatusMark? latest)
    {
        if (_cadence == StatusCadence.Off || (latest is { } last && IsStoppedBy(last)))
            return null;

        return OwingAfter(latest) is { IsLate: true } owing
            ? new StatusDue(owing.DueDate, IsLate: true)
            : new StatusDue(_periods.NextDueFrom(_calendar.Today, latest is { } mark ? _calendar.DayOf(mark.PostedAt) : null), IsLate: false);
    }

    /// <summary>Whether the latest update <paramref name="latest" /> stops the cadence: On hold, Dropped, or a Complete one from Asana in a project not reopened in Hasana.</summary>
    private bool IsStoppedBy(StatusMark latest) => STOPPING_VALUES.Contains(latest.Value) || (latest is { Value: StatusUpdateValue.Complete, IsImported: true } && !IsReopened);
}

using System.Linq.Expressions;
using Hasana.Domain.Calendar;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;

namespace Hasana.Domain.Goals;

/// <summary>What the reminders of an open goal follow: its Status cadence, its Goal period, what its owner was last reminded of and its latest Status update.</summary>
public sealed record GoalReminders(long GoalId, long? OwnerId, GoalPeriod Period, StatusCadence Cadence, DateTimeOffset CadenceSetAt, DateTimeOffset SetAt, DateOnly? UpdateRemindedFor, DateOnly? PeriodRemindedOf, DateTimeOffset? PeriodRemindedAt, DateTimeOffset? LatestPostedAt)
{
    /// <summary>Reads the reminders of a goal.</summary>
    public static readonly Expression<Func<Goal, GoalReminders>> FROM_GOAL = goal => new GoalReminders(
        goal.Id,
        goal.OwnerId,
        goal.Period,
        goal.StatusCadence,
        goal.StatusCadenceSetAt,
        goal.RemindersSetAt,
        goal.UpdateRemindedFor,
        goal.PeriodRemindedOf,
        goal.PeriodRemindedAt,
        goal.StatusUpdates.Max(update => (DateTimeOffset?)update.PostedAt));

    /// <summary>Whether the end of the Goal period, or a later one, was reminded of.</summary>
    private bool IsPeriodReminded => PeriodRemindedOf >= Period.EndsOn;

    /// <summary>The reminder to send today, by a due day of today or one that passed without its reminder; null for none.</summary>
    /// <param name="calendar">The organisation's Working calendar.</param>
    /// <param name="goalYearStartMonth">The month a goal year starts.</param>
    public DueGoalReminder? DueToday(WorkingCalendar calendar, int goalYearStartMonth)
    {
        DueGoalReminder due = new(UpdateDueOn(calendar, goalYearStartMonth), !IsPeriodReminded && HasCome(calendar.LastWorkingDayWithin(Period.StartsOn, Period.EndsOn), calendar));
        return due == default ? null : due;
    }

    /// <summary>The day the open goal's next Status update is due, today or later and no earlier than the goal's first day; null while its cadence is off.</summary>
    /// <param name="calendar">The organisation's Working calendar.</param>
    /// <param name="goalYearStartMonth">The month a goal year starts.</param>
    public DateOnly? NextUpdateDue(WorkingCalendar calendar, int goalYearStartMonth) =>
        Cadence == StatusCadence.Off
            ? null
            : PeriodsOf(calendar, goalYearStartMonth).NextDueFrom(Period.StartsOn > calendar.Today ? Period.StartsOn : calendar.Today, LatestPostedAt is { } postedAt ? calendar.DayOf(postedAt) : null);

    /// <summary>
    ///     Whether what <paramref name="reminder" /> asks of the open goal is still to be done: no update was posted and no other cadence set since, and the Goal period
    ///     had begun by then; or the Goal period was not moved to a later one.
    /// </summary>
    public bool IsWaiting(InboxItem reminder, WorkingCalendar calendar)
    {
        bool isUpdateWaiting = Cadence != StatusCadence.Off && CadenceSetAt <= reminder.CreatedAt && !(LatestPostedAt >= reminder.CreatedAt) && calendar.DayOf(reminder.CreatedAt) >= Period.StartsOn;
        bool isPeriodWaiting = IsPeriodReminded && PeriodRemindedAt <= reminder.CreatedAt;
        return reminder.Kind switch
        {
            NoticeKind.GoalStatusUpdateDue => isUpdateWaiting,
            NoticeKind.GoalPeriodEnding => isPeriodWaiting,
            _ => isUpdateWaiting || isPeriodWaiting,
        };
    }

    /// <summary>The due day of the last cadence period to fall due, on or after the goal's first day, when it has neither an update nor its reminder; else null.</summary>
    private DateOnly? UpdateDueOn(WorkingCalendar calendar, int goalYearStartMonth)
    {
        if (Cadence == StatusCadence.Off)
            return null;

        CadencePeriods periods = PeriodsOf(calendar, goalYearStartMonth);
        StatusPeriod current = periods.PeriodOf(calendar.Today);
        StatusPeriod last = periods.DueDateOf(current) <= calendar.Today ? current : periods.Before(current);
        DateOnly due = periods.DueDateOf(last);
        bool hasUpdate = LatestPostedAt is { } postedAt && calendar.DayOf(postedAt) >= last.First;
        bool isReminded = UpdateRemindedFor >= last.First;
        return periods.IsOwed(last) && due >= Period.StartsOn && !hasUpdate && !isReminded && HasCome(due, calendar) ? due : null;
    }

    private CadencePeriods PeriodsOf(WorkingCalendar calendar, int goalYearStartMonth) => new(Cadence, calendar.DayOf(CadenceSetAt), calendar) { GoalYearStartMonth = goalYearStartMonth };

    /// <summary>Whether <paramref name="due" /> has come, no earlier than the reminders were set.</summary>
    private bool HasCome(DateOnly due, WorkingCalendar calendar) => due <= calendar.Today && due >= calendar.DayOf(SetAt);
}

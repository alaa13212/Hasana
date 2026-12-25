using System.Linq.Expressions;
using Hasana.Domain.Calendar;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;

namespace Hasana.Domain.Goals;

/// <summary>What the reminders of an open goal follow: its Status cadence, its Goal period, the day of its last reminder and its latest Status update.</summary>
public sealed record GoalReminders(long GoalId, long? OwnerId, GoalPeriod Period, StatusCadence Cadence, DateTimeOffset CadenceSetAt, DateTimeOffset SetAt, DateOnly? RemindedOn, DateTimeOffset? LatestPostedAt)
{
    /// <summary>Reads the reminders of a goal.</summary>
    public static readonly Expression<Func<Goal, GoalReminders>> FROM_GOAL = goal => new GoalReminders(
        goal.Id,
        goal.OwnerId,
        goal.Period,
        goal.StatusCadence,
        goal.StatusCadenceSetAt,
        goal.RemindersSetAt,
        goal.RemindedOn,
        goal.StatusUpdates.Max(update => (DateTimeOffset?)update.PostedAt));

    /// <summary>The reminder to send today, by a due day of today or one that passed without its reminder; null for none.</summary>
    /// <param name="calendar">The organisation's Working calendar.</param>
    /// <param name="goalYearStartMonth">The month a goal year starts.</param>
    public NoticeKind? DueToday(WorkingCalendar calendar, int goalYearStartMonth) =>
        (IsUpdateDue(calendar, goalYearStartMonth), IsUnsent(PeriodDueDate(calendar), calendar)) switch
        {
            (true, true) => NoticeKind.GoalPeriodEndingWithUpdateDue,
            (true, false) => NoticeKind.GoalStatusUpdateDue,
            (false, true) => NoticeKind.GoalPeriodEnding,
            _ => null,
        };

    /// <summary>Whether what <paramref name="reminder" /> asks of the open goal is still to be done: no update was posted and no other cadence set since, or the Goal period was not moved to a later one.</summary>
    public bool IsWaiting(InboxItem reminder, WorkingCalendar calendar)
    {
        bool isUpdateWaiting = Cadence != StatusCadence.Off && CadenceSetAt <= reminder.CreatedAt && !(LatestPostedAt >= reminder.CreatedAt);
        bool isPeriodWaiting = PeriodDueDate(calendar) <= calendar.DayOf(reminder.CreatedAt);
        return reminder.Kind switch
        {
            NoticeKind.GoalStatusUpdateDue => isUpdateWaiting,
            NoticeKind.GoalPeriodEnding => isPeriodWaiting,
            _ => isUpdateWaiting || isPeriodWaiting,
        };
    }

    /// <summary>Whether the last cadence period to fall due, due on or after the goal's first day, has neither an update nor its reminder.</summary>
    private bool IsUpdateDue(WorkingCalendar calendar, int goalYearStartMonth)
    {
        if (Cadence == StatusCadence.Off)
            return false;

        CadencePeriods periods = new(Cadence, calendar.DayOf(CadenceSetAt), calendar) { GoalYearStartMonth = goalYearStartMonth };
        StatusPeriod current = periods.PeriodOf(calendar.Today);
        StatusPeriod last = periods.DueDateOf(current) <= calendar.Today ? current : periods.Before(current);
        DateOnly due = periods.DueDateOf(last);
        bool hasUpdate = LatestPostedAt is { } postedAt && calendar.DayOf(postedAt) >= last.First;
        return periods.IsOwed(last) && due >= Period.StartsOn && !hasUpdate && IsUnsent(due, calendar);
    }

    private DateOnly PeriodDueDate(WorkingCalendar calendar) => calendar.LastWorkingDayWithin(Period.StartsOn, Period.EndsOn);

    /// <summary>Whether <paramref name="due" /> has come, no earlier than the reminders were set, and no reminder was sent since.</summary>
    private bool IsUnsent(DateOnly due, WorkingCalendar calendar) => due <= calendar.Today && due >= calendar.DayOf(SetAt) && !(RemindedOn >= due);
}

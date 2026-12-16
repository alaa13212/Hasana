using Hasana.Domain.Calendar;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A time a task waited on its reviewers or decider, during which its Due date stood still.</summary>
[Index(nameof(TaskId))]
public sealed class DueDatePause : ITaskScoped
{
    /// <summary>The fewest working days an answered pause moves the Due date out.</summary>
    public const int LEAST_DAYS_WHEN_ANSWERED = 1;

    /// <summary>The fewest working days a task past its Due date counts as late.</summary>
    public const int LEAST_LATE_DAYS = 1;

    public long Id { get; set; }

    public long TaskId { get; set; }

    public DateTimeOffset PausedAt { get; set; }

    /// <summary>When the Due date started running again; null while it is paused.</summary>
    public DateTimeOffset? ResumedAt { get; set; }

    /// <summary>When the Due date was last changed by hand during the pause; null when it was not.</summary>
    public DateTimeOffset? DueDateChangedAt { get; set; }

    /// <summary>The working days past the Due date when the pause began, 0 when in time; null when the task had no Due date.</summary>
    public int? LateDays { get; set; }

    public TaskItem Task { get; set; } = null!;

    /// <summary>The pause of <paramref name="task" /> beginning now.</summary>
    public static DueDatePause Start(TaskItem task, WorkingCalendar calendar)
    {
        DateOnly today = calendar.Today;
        int? late = task.DueDate is not { } due ? null : today > due ? Math.Max(LEAST_LATE_DAYS, calendar.WorkingDaysBetween(due, today)) : 0;
        return new DueDatePause { TaskId = task.Id, PausedAt = calendar.Now, LateDays = late };
    }

    /// <summary>Ends the pause now and returns the working days it moves the Due date out, at least <paramref name="leastDays" />.</summary>
    public int Resume(WorkingCalendar calendar, int leastDays)
    {
        DateTimeOffset now = calendar.Now;
        ResumedAt = now;
        return Math.Max(leastDays, calendar.WorkingDaysBetween(calendar.DayOf(DueDateChangedAt ?? PausedAt), calendar.DayOf(now)));
    }
}

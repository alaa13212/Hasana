using Hasana.Domain.Calendar;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A time a task waited on its reviewers or decider, during which its Due date stood still.</summary>
[Index(nameof(TaskId))]
public sealed class DueDatePause : ITaskScoped
{
    public long Id { get; set; }

    public long TaskId { get; set; }

    public DateTimeOffset PausedAt { get; set; }

    /// <summary>When the Due date started running again; null while it is paused.</summary>
    public DateTimeOffset? ResumedAt { get; set; }

    /// <summary>When the Due date was last changed by hand during the pause; null when it was not.</summary>
    public DateTimeOffset? DueDateChangedAt { get; set; }

    public TaskItem Task { get; set; } = null!;

    /// <summary>Ends the pause now and returns the working days it moves the Due date out, at least <paramref name="leastDays" />.</summary>
    public int Resume(WorkingCalendar calendar, int leastDays)
    {
        DateTimeOffset now = calendar.Now;
        ResumedAt = now;
        return Math.Max(leastDays, calendar.WorkingDaysBetween(calendar.DayOf(DueDateChangedAt ?? PausedAt), calendar.DayOf(now)));
    }
}

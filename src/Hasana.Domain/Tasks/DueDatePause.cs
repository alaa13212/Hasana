using Hasana.Domain.Calendar;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A time a task waited on its reviewers or decider, during which its Due date stood still.</summary>
[Index(nameof(TaskId))]
public sealed class DueDatePause : ITaskScoped
{
    /// <summary>The fewest working days an answered pause moves the Due date out on a day that waiting has not moved it yet.</summary>
    public const int LEAST_DAYS_WHEN_ANSWERED = 1;

    public long Id { get; set; }

    public long TaskId { get; set; }

    public DateTimeOffset PausedAt { get; set; }

    /// <summary>When the Due date started running again; null while it is paused.</summary>
    public DateTimeOffset? ResumedAt { get; set; }

    /// <summary>When the Due date was last changed by hand or by a Rule during the pause; null when it was not.</summary>
    public DateTimeOffset? DueDateChangedAt { get; set; }

    /// <summary>The working days past the Due date when the pause began, 0 when in time; null when the task had no Due date.</summary>
    public int? LateDays { get; set; }

    /// <summary>The task's Due date as the pause ended, before it moved out; null for none and while it is paused.</summary>
    public DateOnly? DueDateBefore { get; set; }

    /// <summary>The task's Original due date as the pause ended, before it moved out; null for none and while it is paused.</summary>
    public DateOnly? OriginalDueDateBefore { get; set; }

    /// <summary>The Due date the end of the pause left the task with; null for none and while it is paused.</summary>
    public DateOnly? DueDateAfter { get; set; }

    public TaskItem Task { get; set; } = null!;

    /// <summary>The pause of <paramref name="task" /> beginning now.</summary>
    public static DueDatePause Start(TaskItem task, WorkingCalendar calendar)
    {
        int? late = task.DueDate is { } due ? calendar.DaysLate(due, calendar.Today) : null;
        return new DueDatePause { TaskId = task.Id, PausedAt = calendar.Now, LateDays = late };
    }

    /// <summary>Ends the pause now and returns the working days it moves the Due date out, at least <paramref name="leastDays" />.</summary>
    public int Resume(WorkingCalendar calendar, int leastDays)
    {
        DateTimeOffset now = calendar.Now;
        ResumedAt = now;
        return Math.Max(leastDays, calendar.WorkingDaysBetween(calendar.DayOf(DueDateChangedAt ?? PausedAt), calendar.DayOf(now)));
    }

    /// <summary>Whether the Due date of <paramref name="task" /> was changed since the pause ended.</summary>
    public bool IsDueDateChangedSince(TaskItem task) => task.DueDate != DueDateAfter;

    /// <summary>Notes how the end of the pause left <paramref name="task" />, whose Due date and Original due date were as <paramref name="before" /> says until then.</summary>
    public void NoteEnd(TaskItem task, (DateOnly? Due, DateOnly? Original) before)
    {
        (DueDateBefore, OriginalDueDateBefore) = before;
        DueDateAfter = task.DueDate;
    }

    /// <summary>
    ///     Pauses <paramref name="task" /> again at <paramref name="now" /> as if the pause had not ended, its dates back where they were; a Due date changed
    ///     since stays, and only the days from now on move it.
    /// </summary>
    public void Reopen(TaskItem task, DateTimeOffset now)
    {
        ResumedAt = null;
        if (IsDueDateChangedSince(task))
            DueDateChangedAt = now;
        else
            task.PutDueDateBack(DueDateBefore, OriginalDueDateBefore);

        (DueDateBefore, OriginalDueDateBefore, DueDateAfter) = (null, null, null);
    }
}

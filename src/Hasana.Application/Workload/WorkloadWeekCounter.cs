using Hasana.Domain.Calendar;

namespace Hasana.Application.Workload;

/// <summary>
///     Adds up a member's weeks: in task count, a task counts once in every week it spans; in a number field, its value is spread evenly over the
///     working days it spans, or falls in the week of its Due date when it spans none.
/// </summary>
public sealed class WorkloadWeekCounter(WorkingCalendar calendar, bool isTaskCount)
{
    /// <summary>The load of the week starting on <paramref name="start" /> among <paramref name="tasks" />.</summary>
    public WorkloadWeek Count(DateOnly start, IReadOnlyList<WorkloadTask> tasks)
    {
        DateOnly end = WorkingCalendar.EndOfWeek(start);
        List<WorkloadTask> spanning = tasks.Where(task => task.StartDate <= end && task.DueDate >= start).ToList();
        ILookup<WorkloadTaskKind, decimal> loads = spanning.ToLookup(task => task.Kind, task => LoadOf(task, start));
        int unvalued = isTaskCount ? 0 : spanning.Count(task => task.Value is null);
        return new WorkloadWeek(start, loads[WorkloadTaskKind.InView].Sum(), loads[WorkloadTaskKind.Other].Sum(), loads[WorkloadTaskKind.Private].Sum(), unvalued);
    }

    /// <summary>The share of <paramref name="task" /> that falls in the week starting on <paramref name="start" />.</summary>
    private decimal LoadOf(WorkloadTask task, DateOnly start)
    {
        DateOnly end = WorkingCalendar.EndOfWeek(start);
        if (isTaskCount)
            return 1;
        if (task.Value is not { } value)
            return 0;

        int span = WorkingDays(task.StartDate, task.DueDate);
        if (span == 0)
            return task.DueDate <= end ? value : 0;

        DateOnly from = task.StartDate > start ? task.StartDate : start;
        DateOnly to = task.DueDate < end ? task.DueDate : end;
        return value * WorkingDays(from, to) / span;
    }

    /// <summary>The working days from <paramref name="first" /> to <paramref name="last" />, both included.</summary>
    private int WorkingDays(DateOnly first, DateOnly last) => calendar.WorkingDaysBetween(first.AddDays(-1), last);
}

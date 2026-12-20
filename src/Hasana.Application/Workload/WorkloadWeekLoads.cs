using Hasana.Domain.Calendar;
using Hasana.Domain.Capacity;

namespace Hasana.Application.Workload;

/// <summary>
///     Sums the load of a member's weeks in a measure: in task count, a task counts once in every week it spans; in a number field, its value is
///     spread evenly over the working days it spans, or falls in the week of its Due date when it spans none.
/// </summary>
public sealed class WorkloadWeekLoads(WorkingCalendar calendar, WeeklyCapacityMeasure measure)
{
    /// <summary>The load of the week starting on <paramref name="start" /> among <paramref name="tasks" />.</summary>
    public WorkloadWeek Sum(DateOnly start, IReadOnlyList<WorkloadTask> tasks)
    {
        DateOnly end = WorkingCalendar.EndOfWeek(start);
        List<WorkloadTask> spanning = tasks.Where(task => task.StartDate <= end && task.DueDate >= start).ToList();
        if (measure.IsTaskCount)
        {
            ILookup<WorkloadTaskKind, WorkloadTask> counted = spanning.ToLookup(task => task.Kind);
            return new WorkloadWeek(start, counted[WorkloadTaskKind.InView].Count(), counted[WorkloadTaskKind.Other].Count(), counted[WorkloadTaskKind.Private].Count());
        }

        ILookup<WorkloadTaskKind, decimal> loads = spanning.ToLookup(task => task.Kind, ShareOf);
        return new WorkloadWeek(start, loads[WorkloadTaskKind.InView].Sum(), loads[WorkloadTaskKind.Other].Sum(), loads[WorkloadTaskKind.Private].Sum(),
            spanning.Count(task => task.Value is null));

        // The share of the task's value that falls in this week.
        decimal ShareOf(WorkloadTask task)
        {
            if (task.Value is not { } value)
                return 0;

            int span = WorkingDays(task.StartDate, task.DueDate);
            if (span == 0)
                return task.DueDate <= end ? value : 0;

            DateOnly from = task.StartDate > start ? task.StartDate : start;
            DateOnly to = task.DueDate < end ? task.DueDate : end;
            return value * WorkingDays(from, to) / span;
        }
    }

    /// <summary>The working days from <paramref name="first" /> to <paramref name="last" />, both included.</summary>
    private int WorkingDays(DateOnly first, DateOnly last) => calendar.WorkingDaysBetween(first.AddDays(-1), last);
}

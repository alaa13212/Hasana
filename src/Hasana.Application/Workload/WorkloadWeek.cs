using Hasana.Domain.Calendar;

namespace Hasana.Application.Workload;

/// <summary>How many tasks one member holds in one week: of the view's projects, of others, and those the reader may not read.</summary>
public sealed record WorkloadWeek(DateOnly Start, int InView, int Other, int Private)
{
    /// <summary>Every task of the week.</summary>
    public int Total => InView + Other + Private;

    /// <summary>The count of the week starting on <paramref name="start" /> among <paramref name="tasks" />.</summary>
    public static WorkloadWeek From(DateOnly start, IReadOnlyList<WorkloadTask> tasks)
    {
        DateOnly end = start.AddDays(WorkingCalendar.DAYS_IN_WEEK - 1);
        ILookup<WorkloadTaskKind, WorkloadTask> spanning = tasks.Where(task => task.StartDate <= end && task.DueDate >= start).ToLookup(task => task.Kind);
        return new WorkloadWeek(start, spanning[WorkloadTaskKind.InView].Count(), spanning[WorkloadTaskKind.Other].Count(), spanning[WorkloadTaskKind.Private].Count());
    }
}

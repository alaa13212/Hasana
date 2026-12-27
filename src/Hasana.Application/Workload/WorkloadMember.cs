using Hasana.Application.People;

namespace Hasana.Application.Workload;

/// <summary>
///     A member's row of a Workload: their Weekly capacity in the Workload's measure, null for a field name with none, each week shown and the
///     tasks spanning them, earliest first.
/// </summary>
public sealed record WorkloadMember(PersonSummary Person, decimal? Capacity, IReadOnlyList<WorkloadWeek> Weeks, IReadOnlyList<WorkloadTask> Tasks)
{
    /// <summary>The row without the task with <paramref name="taskId" />, whose load <paramref name="loads" /> takes off its weeks.</summary>
    public WorkloadMember Without(long taskId, WorkloadWeekLoads loads) => Tasks.FirstOrDefault(task => task.TaskId == taskId) is { } left
        ? this with { Tasks = Tasks.Where(task => task != left).ToList(), Weeks = Weeks.Select(week => week.Less(loads.Sum(week.Start, [left]))).ToList() }
        : this;

    /// <summary>The row with <paramref name="task" />, whose load <paramref name="loads" /> adds to its weeks.</summary>
    public WorkloadMember With(WorkloadTask task, WorkloadWeekLoads loads) => this with
    {
        Tasks = WorkloadTask.InOrder([.. Tasks, task]),
        Weeks = Weeks.Select(week => week.Plus(loads.Sum(week.Start, [task]))).ToList(),
    };
}

namespace Hasana.Application.Workload;

/// <summary>
///     A dated task on a member's Workload with a project the reader may read that lists it, starting on its Due date when it has no Start date;
///     no id, name or project when the reader may not read it.
///     In a custom field, its value, a duration in hours, from the first Home whose project has the field, null when it has none; null in task count.
/// </summary>
public sealed record WorkloadTask(long? TaskId, string? Name, string? ProjectName, DateOnly StartDate, DateOnly DueDate, WorkloadTaskKind Kind, decimal? Value = null)
{
    /// <summary>The task <paramref name="readout" /> holds, without its id, name and project when the reader may not read it.</summary>
    public static WorkloadTask From(WorkloadTaskReadout readout)
    {
        DateOnly start = readout.StartDate ?? readout.DueDate;
        return readout.Kind == WorkloadTaskKind.Private
            ? new WorkloadTask(null, null, null, start, readout.DueDate, readout.Kind, readout.Value)
            : new WorkloadTask(readout.TaskId, readout.Name, readout.ProjectName, start, readout.DueDate, readout.Kind, readout.Value);
    }

    /// <summary>The <paramref name="tasks" /> as a row lists them: earliest first.</summary>
    public static IReadOnlyList<WorkloadTask> InOrder(IEnumerable<WorkloadTask> tasks) => tasks.OrderBy(task => task.StartDate).ThenBy(task => task.DueDate).ThenBy(task => task.TaskId).ToList();

    /// <summary>The task with both dates <paramref name="days" /> later, earlier when below 0.</summary>
    public WorkloadTask By(int days) => this with { StartDate = StartDate.AddDays(days), DueDate = DueDate.AddDays(days) };

    /// <summary>The task as the reader sees it: one they may not read keeps its dates and kind, and shows no value though its weeks sum it.</summary>
    public WorkloadTask AsShown() => Kind == WorkloadTaskKind.Private ? this with { Value = null } : this;
}

/// <summary>A dated task as it is read for a Workload, whoever may read it.</summary>
public readonly record struct WorkloadTaskReadout(long TaskId, string Name, string? ProjectName, DateOnly? StartDate, DateOnly DueDate, WorkloadTaskKind Kind, decimal? Value);

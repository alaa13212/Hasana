namespace Hasana.Application.Workload;

/// <summary>
///     A dated task on a member's Workload with a project the reader may read that lists it, starting on its Due date when it has no Start date;
///     no id, name or project when the reader may not read it.
///     In a number field, its value from the first Home whose project has the field, null when it has none; null in task count.
/// </summary>
public sealed record WorkloadTask(long? TaskId, string? Name, string? ProjectName, DateOnly StartDate, DateOnly DueDate, WorkloadTaskKind Kind, decimal? Value = null);

namespace Hasana.Application.Workload;

/// <summary>
///     A dated task on a member's Workload, starting on its Due date when it has no Start date; no id or name when the reader may not read it.
///     In a number field, its value from the first Home whose project has the field, null when it has none; null in task count.
/// </summary>
public sealed record WorkloadTask(long? TaskId, string? Name, DateOnly StartDate, DateOnly DueDate, WorkloadTaskKind Kind, decimal? Value = null);

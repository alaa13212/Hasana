namespace Hasana.Application.Workload;

/// <summary>A dated task on a member's Workload, starting on its Due date when it has no Start date; no id or name when the reader may not read it.</summary>
public sealed record WorkloadTask(long? TaskId, string? Name, DateOnly StartDate, DateOnly DueDate, WorkloadTaskKind Kind);

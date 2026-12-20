namespace Hasana.Application.Tasks;

/// <summary>A dependent task a shift left in conflict with its dates as they were, and why.</summary>
/// <param name="Name">The task's name; null for one the caller may not read, shown as Private task.</param>
public sealed record KeptTask(long TaskId, string? Name, ShiftKeptReason Reason);

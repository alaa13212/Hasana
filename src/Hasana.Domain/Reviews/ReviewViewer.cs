namespace Hasana.Domain.Reviews;

/// <summary>A person looking at or acting on a task's reviews.</summary>
public readonly record struct ReviewViewer(long PersonId, bool CanChange, bool IsTaskClosed, bool CanRoute = false);
